#!/usr/bin/env python3
"""Generate native TIA Portal V21 FBD XML blocks for Tanque do Vitin stage 1."""

from __future__ import annotations

import argparse
from dataclasses import dataclass, field
from pathlib import Path
from xml.sax.saxutils import escape


ROOT = Path(__file__).resolve().parents[1]
DEFAULT_OUTPUT = ROOT / "tmp" / "tank_fbd_generated"
HMI_PLC_TAGS = {
    "HMI_Production", "HMI_Standby", "PumpPermissive", "FV0001_Open",
    "BBA0001_Run", "SV0001_Open", "ZSH0001", "ZSL0001", "FAH0001",
    "FALL0001", "LAHH0001", "LAH0001", "LAL0001", "LALL0001",
    "FC1_Interlock", "FC2_ForcedManual", "PumpTrip", "XSTrip",
    "LevelPercent", "FT0001_m3h", "FT0002_m3h", "LevelSPPercent",
    "FlowSP_m3h", "PumpSpeedPercent",
}
Endpoint = tuple[str, int, str | None]


@dataclass
class Network:
    title: str
    comment: str = ""
    parts: list[str] = field(default_factory=list)
    wires: list[str] = field(default_factory=list)
    next_uid: int = 21

    def uid(self) -> int:
        value = self.next_uid
        self.next_uid += 1
        return value

    def access(self, scope: str, components: list[str]) -> int:
        uid = self.uid()
        symbol = "".join(
            f'<Component Name="{escape(component, {chr(34): "&quot;"})}" />'
            for component in components
        )
        self.parts.append(f'<Access Scope="{scope}" UId="{uid}"><Symbol>{symbol}</Symbol></Access>')
        return uid

    def local(self, name: str) -> int:
        return self.access("LocalVariable", [name])

    def global_(self, path: str) -> int:
        return self.access("GlobalVariable", path.split("."))

    def variable(self, path: str) -> Endpoint:
        if "." in path or path in HMI_PLC_TAGS:
            return ("ident", self.global_(path), None)
        return ("ident", self.local(path), None)

    def target(self, path: str) -> int:
        return self.global_(path) if "." in path or path in HMI_PLC_TAGS else self.local(path)

    def literal(self, data_type: str, value: str) -> int:
        uid = self.uid()
        self.parts.append(
            f'<Access Scope="LiteralConstant" UId="{uid}"><Constant>'
            f'<ConstantType>{escape(data_type)}</ConstantType>'
            f'<ConstantValue>{escape(value)}</ConstantValue>'
            f'</Constant></Access>'
        )
        return uid

    def constant(self, data_type: str, value: str) -> Endpoint:
        return ("ident", self.literal(data_type, value), None)

    def part(
        self,
        name: str,
        cardinality: int | None = None,
        negated: tuple[str, ...] = (),
        type_templates: dict[str, str] | None = None,
        disabled_eno: bool | None = None,
    ) -> int:
        uid = self.uid()
        children: list[str] = []
        if cardinality is not None:
            children.append(f'<TemplateValue Name="Card" Type="Cardinality">{cardinality}</TemplateValue>')
        for template_name, data_type in (type_templates or {}).items():
            children.append(
                f'<TemplateValue Name="{escape(template_name)}" Type="Type">{escape(data_type)}</TemplateValue>'
            )
        children.extend(f'<Negated Name="{escape(pin)}" />' for pin in negated)
        disabled_eno_attribute = "" if disabled_eno is None else f' DisabledENO="{str(disabled_eno).lower()}"'
        self.parts.append(
            f'<Part Name="{escape(name)}" UId="{uid}"{disabled_eno_attribute}>{"".join(children)}</Part>'
        )
        return uid

    def wire(self, endpoints: list[Endpoint]) -> None:
        uid = self.uid()
        body: list[str] = []
        for kind, target_uid, name in endpoints:
            if kind == "ident":
                body.append(f'<IdentCon UId="{target_uid}" />')
            elif kind == "name":
                body.append(f'<NameCon UId="{target_uid}" Name="{escape(name or "")}" />')
            elif kind == "powerrail":
                body.append("<Powerrail />")
            elif kind == "open":
                body.append(f'<OpenCon UId="{target_uid}" />')
            else:
                raise ValueError(f"unsupported endpoint kind: {kind}")
        self.wires.append(f'<Wire UId="{uid}">{"".join(body)}</Wire>')

    def logic(self, operation: str, inputs: list[Endpoint], negated: tuple[int, ...] = ()) -> Endpoint:
        names = tuple(f"in{index + 1}" for index in negated)
        part = self.part(operation, cardinality=len(inputs), negated=names)
        for index, source in enumerate(inputs, start=1):
            self.wire([source, ("name", part, f"in{index}")])
        return ("name", part, "out")

    def and_(self, *inputs: Endpoint, negated: tuple[int, ...] = ()) -> Endpoint:
        return self.logic("A", list(inputs), negated)

    def or_(self, *inputs: Endpoint, negated: tuple[int, ...] = ()) -> Endpoint:
        return self.logic("O", list(inputs), negated)

    def compare(self, operation: str, in1: Endpoint, in2: Endpoint, data_type: str = "Real") -> Endpoint:
        part = self.part(operation, type_templates={"SrcType": data_type})
        self.wire([in1, ("name", part, "in1")])
        self.wire([in2, ("name", part, "in2")])
        return ("name", part, "out")

    def assign_bool(self, target: str, source: Endpoint) -> None:
        operand = self.target(target)
        coil = self.part("Coil")
        self.wire([source, ("name", coil, "in")])
        self.wire([("ident", operand, None), ("name", coil, "operand")])

    def value_expr(
        self,
        operation: str,
        in1: Endpoint,
        in2: Endpoint,
        data_type: str = "Real",
        enable: Endpoint | None = None,
    ) -> Endpoint:
        cardinality = 2 if operation in {"Add", "Mul"} else None
        part = self.part(operation, cardinality=cardinality, type_templates={"SrcType": data_type})
        self.wire([enable or self.constant("Bool", "true"), ("name", part, "en")])
        self.wire([in1, ("name", part, "in1")])
        self.wire([in2, ("name", part, "in2")])
        return ("name", part, "out")

    def assign_value(
        self,
        target: str,
        source: Endpoint,
        data_type: str = "Real",
        enable: Endpoint | None = None,
    ) -> None:
        zero = "0" if data_type == "Int" else "0.0"
        result = self.value_expr("Add", source, self.constant(data_type, zero), data_type, enable)
        self.wire([result, ("ident", self.target(target), None)])

    def limit(
        self,
        target: str,
        minimum: Endpoint,
        value: Endpoint,
        maximum: Endpoint,
        enable: Endpoint | None = None,
    ) -> None:
        part = self.part("Limit", type_templates={"value_type": "Real"}, disabled_eno=False)
        self.wire([enable or self.constant("Bool", "true"), ("name", part, "en")])
        self.wire([minimum, ("name", part, "min")])
        self.wire([value, ("name", part, "in")])
        self.wire([maximum, ("name", part, "max")])
        self.wire([("name", part, "out"), ("ident", self.target(target), None)])
        open_uid = self.uid()
        self.wire([("name", part, "eno"), ("open", open_uid, None)])

    def clamp(self, target: str, minimum: str, maximum: str) -> None:
        low = self.compare("Le", self.variable(target), self.constant("Real", minimum))
        self.assign_value(target, self.constant("Real", minimum), enable=low)
        high = self.compare("Ge", self.variable(target), self.constant("Real", maximum))
        self.assign_value(target, self.constant("Real", maximum), enable=high)

    def call_fb(self, block_name: str, instance_name: str) -> None:
        uid = self.uid()
        instance_uid = self.uid()
        self.parts.append(
            f'<Call UId="{uid}"><CallInfo Name="{escape(block_name)}" BlockType="FB">'
            f'<Instance Scope="GlobalVariable" UId="{instance_uid}">'
            f'<Component Name="{escape(instance_name)}" /></Instance></CallInfo></Call>'
        )
        self.wire([self.constant("Bool", "true"), ("name", uid, "en")])
        open_uid = self.uid()
        self.wire([("name", uid, "eno"), ("open", open_uid, None)])


def members_xml(items: list[tuple[str, str]], start_values: bool = False) -> str:
    result: list[str] = []
    for name, data_type in items:
        start = "<StartValue>FALSE</StartValue>" if start_values and data_type == "Bool" else ""
        result.append(f'<Member Name="{escape(name)}" Datatype="{escape(data_type)}">{start}</Member>')
    return "".join(result)


def fc_interface(inputs: list[tuple[str, str]], outputs: list[tuple[str, str]]) -> str:
    return (
        '<Sections xmlns="http://www.siemens.com/automation/Openness/SW/Interface/v5">'
        f'<Section Name="Input">{members_xml(inputs)}</Section>'
        f'<Section Name="Output">{members_xml(outputs)}</Section>'
        '<Section Name="InOut" /><Section Name="Temp" /><Section Name="Constant" />'
        '<Section Name="Return"><Member Name="Ret_Val" Datatype="Void" /></Section>'
        '</Sections>'
    )


def fb_interface(statics: list[tuple[str, str]], temps: list[tuple[str, str]]) -> str:
    return (
        '<Sections xmlns="http://www.siemens.com/automation/Openness/SW/Interface/v5">'
        '<Section Name="Input" /><Section Name="Output" /><Section Name="InOut" />'
        f'<Section Name="Static">{members_xml(statics, start_values=True)}</Section>'
        f'<Section Name="Temp">{members_xml(temps)}</Section><Section Name="Constant" />'
        '</Sections>'
    )


def ob_interface() -> str:
    return (
        '<Sections xmlns="http://www.siemens.com/automation/Openness/SW/Interface/v5">'
        '<Section Name="Input">'
        '<Member Name="Initial_Call" Datatype="Bool" Informative="true" />'
        '<Member Name="Remanence" Datatype="Bool" Informative="true" />'
        '</Section><Section Name="Temp" /><Section Name="Constant" /></Sections>'
    )


def network_xml(network: Network, compile_id: int) -> str:
    return (
        f'<SW.Blocks.CompileUnit ID="{compile_id}" CompositionName="CompileUnits">'
        '<AttributeList><NetworkSource>'
        '<FlgNet xmlns="http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v5">'
        f'<Parts>{"".join(network.parts)}</Parts><Wires>{"".join(network.wires)}</Wires>'
        '</FlgNet></NetworkSource><ProgrammingLanguage>FBD</ProgrammingLanguage></AttributeList>'
        '<ObjectList>'
        f'<MultilingualText ID="{compile_id + 1}" CompositionName="Comment"><ObjectList>'
        f'<MultilingualTextItem ID="{compile_id + 2}" CompositionName="Items"><AttributeList>'
        f'<Culture>en-US</Culture><Text>{escape(network.comment)}</Text>'
        '</AttributeList></MultilingualTextItem></ObjectList></MultilingualText>'
        f'<MultilingualText ID="{compile_id + 3}" CompositionName="Title"><ObjectList>'
        f'<MultilingualTextItem ID="{compile_id + 4}" CompositionName="Items"><AttributeList>'
        f'<Culture>en-US</Culture><Text>{escape(network.title)}</Text>'
        '</AttributeList></MultilingualTextItem></ObjectList></MultilingualText>'
        '</ObjectList></SW.Blocks.CompileUnit>'
    )


def block_xml(
    block_type: str,
    name: str,
    number: int,
    interface: str,
    networks: list[Network],
    secondary_type: str | None = None,
) -> str:
    compile_units: list[str] = []
    object_id = 3
    for network in networks:
        compile_units.append(network_xml(network, object_id))
        object_id += 5
    memory_reserve = '<MemoryReserve>100</MemoryReserve>' if block_type == "FB" else ""
    secondary = f'<SecondaryType>{secondary_type}</SecondaryType>' if secondary_type else ""
    return f'''<?xml version="1.0" encoding="utf-8"?>
<Document>
  <Engineering version="V21" />
  <DocumentInfo><Created>2026-08-03T16:40:00Z</Created><ExportSetting>None</ExportSetting><InstalledProducts>
    <Product><DisplayName>Totally Integrated Automation Portal</DisplayName><DisplayVersion>V21</DisplayVersion></Product>
    <Product><DisplayName>STEP 7 Professional</DisplayName><DisplayVersion>V21</DisplayVersion></Product>
  </InstalledProducts></DocumentInfo>
  <SW.Blocks.{block_type} ID="0">
    <AttributeList><HeaderVersion>1.0</HeaderVersion><Interface>{interface}</Interface>
      <MemoryLayout>Optimized</MemoryLayout>{memory_reserve}<Name>{escape(name)}</Name><Namespace /><Number>{number}</Number>
      <ProgrammingLanguage>FBD</ProgrammingLanguage>{secondary}<SetENOAutomatically>false</SetENOAutomatically>
    </AttributeList>
    <ObjectList>
      <MultilingualText ID="1" CompositionName="Comment"><ObjectList><MultilingualTextItem ID="2" CompositionName="Items"><AttributeList><Culture>en-US</Culture><Text /></AttributeList></MultilingualTextItem></ObjectList></MultilingualText>
      {''.join(compile_units)}
      <MultilingualText ID="{object_id}" CompositionName="Title"><ObjectList><MultilingualTextItem ID="{object_id + 1}" CompositionName="Items"><AttributeList><Culture>en-US</Culture><Text>{escape(name)}</Text></AttributeList></MultilingualTextItem></ObjectList></MultilingualText>
    </ObjectList>
  </SW.Blocks.{block_type}>
</Document>
'''


def new_network(title: str, comment: str) -> Network:
    return Network(title=title, comment=comment)


def generate_tank_networks() -> list[Network]:
    db = "DB_TankStage1"
    op = f"{db}.Operator"
    io = f"{db}.IO"
    bp = f"{db}.Bypass"
    alarm = f"{db}.Alarm"
    status = f"{db}.Status"
    sim = f"{db}.Simulation"
    networks: list[Network] = []

    n = new_network("Standby", "Seleciona standby, desabilita automáticos e limpa as demandas memorizadas.")
    standby = n.variable(f"{op}.CmdStandby")
    n.assign_value(f"{status}.State", n.constant("Int", "0"), "Int", standby)
    for path in (f"{op}.FC1Auto", f"{op}.FC2Auto", f"{op}.PumpAuto", f"{op}.XSAuto", "AutoPumpDemand", "AutoXSDemand"):
        n.assign_bool(path, n.and_(n.variable(path), n.variable(f"{op}.CmdStandby"), negated=(1,)))
    networks.append(n)

    n = new_network("Production", "Seleciona produção e habilita os quatro controles automáticos.")
    production_cmd = n.variable(f"{op}.CmdProduction")
    n.assign_value(f"{status}.State", n.constant("Int", "1"), "Int", production_cmd)
    for path in (f"{op}.FC1Auto", f"{op}.FC2Auto", f"{op}.PumpAuto", f"{op}.XSAuto"):
        n.assign_bool(path, n.or_(n.variable(path), n.variable(f"{op}.CmdProduction")))
    networks.append(n)

    n = new_network("Consume state commands", "Transforma os comandos de modo em pulsos de uma varredura.")
    n.assign_bool(f"{op}.CmdStandby", n.constant("Bool", "false"))
    n.assign_bool(f"{op}.CmdProduction", n.constant("Bool", "false"))
    networks.append(n)

    n = new_network("Operating state", "Decodifica o estado numérico em Standby e Production.")
    n.assign_bool(f"{status}.Standby", n.compare("Eq", n.variable(f"{status}.State"), n.constant("Int", "0"), "Int"))
    n.assign_bool(f"{status}.Production", n.compare("Eq", n.variable(f"{status}.State"), n.constant("Int", "1"), "Int"))
    networks.append(n)

    n = new_network("HMI setpoint initialization", "Inicializa os setpoints absolutos da HMI uma unica vez apos a partida da CPU.")
    n.assign_value(
        "LevelSPPercent",
        n.constant("Real", "70.0"),
        enable=n.and_(n.variable("HmiInitialized"), negated=(0,)),
    )
    n.assign_value(
        "FlowSP_m3h",
        n.constant("Real", "250.0"),
        enable=n.and_(n.variable("HmiInitialized"), negated=(0,)),
    )
    n.assign_bool("HmiInitialized", n.constant("Bool", "true"))
    networks.append(n)

    n = new_network("HMI setpoint input", "Copia para o controle os setpoints escritos pela tela em memoria absoluta.")
    n.assign_value(f"{op}.LevelControlSPPercent", n.variable("LevelSPPercent"))
    n.assign_value(f"{op}.OutletFlowSP_m3h", n.variable("FlowSP_m3h"))
    networks.append(n)

    for title, target, maximum in (
        ("Limit level SP", f"{op}.LevelControlSPPercent", "100.0"),
        ("Limit pump start SP", f"{op}.PumpStartLevelSPPercent", "100.0"),
        ("Limit outlet flow SP", f"{op}.OutletFlowSP_m3h", "500.0"),
    ):
        n = new_network(title, "Limita o parâmetro do operador à faixa de engenharia.")
        n.clamp(target, "0.0", maximum)
        networks.append(n)

    n = new_network("Simulation input mapping", "Atualiza transmissores e retorno da bomba somente quando a simulação está habilitada.")
    sim_enabled = n.variable(f"{sim}.Enable")
    n.assign_value(f"{io}.LT0001_AI", n.variable(f"{sim}.TankLevelPercent"), enable=sim_enabled)
    hold_running = n.or_(
        n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{sim}.PumpRunning")),
        n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{io}.BBA0001R_DI"), negated=(0,)),
    )
    n.assign_bool(f"{io}.BBA0001R_DI", hold_running)
    networks.append(n)

    n = new_network("Process values", "Copia as entradas de processo para variáveis temporárias do FB.")
    n.assign_value("LevelPV", n.variable(f"{io}.LT0001_AI"))
    n.assign_value("InletFlowPV", n.variable(f"{io}.FT0001_AI"))
    n.assign_value("OutletFlowPV", n.variable(f"{io}.FT0002_AI"))
    networks.append(n)

    for title, target, operation, pv, threshold in (
        ("FAH-0001", f"{alarm}.FAH0001", "Ge", "InletFlowPV", "450.0"),
        ("LAHH-0001", f"{alarm}.LAHH0001", "Ge", "LevelPV", "95.0"),
        ("LAH-0001", f"{alarm}.LAH0001", "Ge", "LevelPV", "90.0"),
        ("LAL-0001", f"{alarm}.LAL0001", "Le", "LevelPV", "20.0"),
        ("LALL-0001", f"{alarm}.LALL0001", "Le", "LevelPV", "10.0"),
    ):
        n = new_network(title, f"Gera o alarme {title} a partir do valor de processo.")
        n.assign_bool(target, n.compare(operation, n.variable(pv), n.constant("Real", threshold)))
        networks.append(n)

    n = new_network("FALL-0001", "Gera baixo fluxo de entrada apenas no modo Production.")
    n.assign_bool(
        f"{alarm}.FALL0001",
        n.and_(n.variable(f"{status}.Production"), n.compare("Le", n.variable("InletFlowPV"), n.constant("Real", "50.0"))),
    )
    networks.append(n)

    n = new_network("FC1 high-high interlock", "Memoriza LAHH e rearma abaixo do SP; o bypass sempre libera FC-0001.")
    at_or_above_sp = n.compare("Ge", n.variable("LevelPV"), n.variable(f"{op}.LevelControlSPPercent"))
    keep = n.and_(n.variable("FC1HighHighLatch"), at_or_above_sp)
    set_or_keep = n.or_(n.variable(f"{alarm}.LAHH0001"), keep)
    n.assign_bool("FC1HighHighLatch", n.and_(set_or_keep, n.variable(f"{bp}.FC1HighHighLevel"), negated=(1,)))
    networks.append(n)

    n = new_network("Pump trip cause", "Detecta bomba operando com XS fechada ou nível muito baixo, respeitando bypasses.")
    xs_closed = n.and_(
        n.variable(f"{io}.BBA0001R_DI"),
        n.variable(f"{io}.ZSH0001_DI"),
        n.variable(f"{bp}.PumpXSClosed"),
        negated=(1, 2),
    )
    low_level = n.and_(n.variable(f"{alarm}.LALL0001"), n.variable(f"{bp}.PumpLowLowLevel"), negated=(1,))
    n.assign_bool("PumpTripCause", n.or_(xs_closed, low_level))
    networks.append(n)

    n = new_network("XS trip cause", "Detecta nível muito baixo para a válvula XS, respeitando bypass.")
    n.assign_bool("XSTripCause", n.and_(n.variable(f"{alarm}.LALL0001"), n.variable(f"{bp}.XSLowLowLevel"), negated=(1,)))
    networks.append(n)

    for title, cause, latch in (
        ("Pump trip latch", "PumpTripCause", "PumpTripLatch"),
        ("XS trip latch", "XSTripCause", "XSTripLatch"),
    ):
        n = new_network(title, "Memoriza o trip; ResetTrips rearma somente após a causa desaparecer.")
        keep = n.and_(n.variable(latch), n.variable(f"{op}.ResetTrips"), negated=(1,))
        n.assign_bool(latch, n.or_(n.variable(cause), keep))
        networks.append(n)

    n = new_network("Consume reset", "Consome ResetTrips como pulso de uma varredura.")
    n.assign_bool(f"{op}.ResetTrips", n.constant("Bool", "false"))
    networks.append(n)

    n = new_network("FC1 command selection", "Seleciona manual ou calcula o erro do controle proporcional de nível.")
    n.assign_value("FVCommand", n.variable(f"{op}.FVManualPercent"))
    auto_enable = n.and_(n.variable(f"{op}.FC1Auto"), n.variable(f"{status}.Production"))
    error = n.value_expr("Sub", n.variable(f"{op}.LevelControlSPPercent"), n.variable("LevelPV"), enable=auto_enable)
    n.wire([error, ("ident", n.target("FVCommand"), None)])
    networks.append(n)

    n = new_network("FC1 proportional gain", "Aplica Kp ao erro somente em automático e Production.")
    auto_enable = n.and_(n.variable(f"{op}.FC1Auto"), n.variable(f"{status}.Production"))
    auto_command = n.value_expr("Mul", n.variable("FVCommand"), n.variable(f"{op}.FC1Kp"), enable=auto_enable)
    n.wire([auto_command, ("ident", n.target("FVCommand"), None)])
    networks.append(n)

    n = new_network("FC1 output", "Limita FC-0001 a 0..100% e força zero no intertravamento.")
    n.clamp("FVCommand", "0.0", "100.0")
    n.assign_value("FVCommand", n.constant("Real", "0.0"), enable=n.variable("FC1HighHighLatch"))
    n.assign_value(f"{io}.FV0001_AO", n.variable("FVCommand"))
    networks.append(n)

    for title, target in (("Automatic pump demand", "AutoPumpDemand"), ("Automatic XS demand", "AutoXSDemand")):
        n = new_network(title, "Liga no SP de partida e desliga em LAL-0001.")
        start = n.compare("Ge", n.variable("LevelPV"), n.variable(f"{op}.PumpStartLevelSPPercent"))
        n.assign_bool(target, n.and_(n.or_(n.variable(target), start), n.variable(f"{alarm}.LAL0001"), negated=(1,)))
        networks.append(n)

    n = new_network("Production mode enforcement", "Fora de Production, FC2, bomba e XS permanecem em manual.")
    for path in (f"{op}.FC2Auto", f"{op}.PumpAuto", f"{op}.XSAuto"):
        n.assign_bool(path, n.and_(n.variable(path), n.variable(f"{status}.Production")))
    networks.append(n)

    n = new_network("XS request", "Seleciona demanda manual/automática da XS e aplica estado e trip.")
    selected = n.or_(
        n.and_(n.variable(f"{op}.XSAuto"), n.variable("AutoXSDemand")),
        n.and_(n.variable(f"{op}.XSAuto"), n.variable(f"{op}.XSManualOpen"), negated=(0,)),
    )
    request = n.and_(n.variable(f"{status}.Production"), selected, n.variable("XSTripLatch"), negated=(2,))
    n.assign_bool("XSRequest", request)
    n.assign_bool(f"{io}.SV0001_DO", n.variable("XSRequest"))
    networks.append(n)

    n = new_network("XS simulated open feedback", "Simula o fim de curso aberto e preserva a entrada real quando desabilitada.")
    zsh = n.or_(
        n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{io}.SV0001_DO")),
        n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{io}.ZSH0001_DI"), negated=(0,)),
    )
    n.assign_bool(f"{io}.ZSH0001_DI", zsh)
    networks.append(n)

    n = new_network("XS simulated closed feedback", "Simula o fim de curso fechado e preserva a entrada real quando desabilitada.")
    zsl = n.or_(
        n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{io}.SV0001_DO"), negated=(1,)),
        n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{io}.ZSL0001_DI"), negated=(0,)),
    )
    n.assign_bool(f"{io}.ZSL0001_DI", zsl)
    networks.append(n)

    n = new_network("Pump permissive", "Permite partida com XS aberta e nível suficiente, ou pelos bypasses correspondentes.")
    xs_ok = n.or_(n.variable(f"{io}.ZSH0001_DI"), n.variable(f"{bp}.PumpPermissiveXSOpen"))
    level_ok = n.or_(
        n.compare("Ge", n.variable("LevelPV"), n.variable(f"{op}.PumpStartLevelSPPercent")),
        n.variable(f"{bp}.PumpPermissiveLevel"),
    )
    n.assign_bool(f"{status}.PumpPermissive", n.and_(xs_ok, level_ok))
    networks.append(n)

    n = new_network("Pump request", "Seleciona demanda manual/automática e aplica estado, permissivo e trip.")
    selected = n.or_(
        n.and_(n.variable(f"{op}.PumpAuto"), n.variable("AutoPumpDemand")),
        n.and_(n.variable(f"{op}.PumpAuto"), n.variable(f"{op}.PumpManualRun"), negated=(0,)),
    )
    request = n.and_(
        n.variable(f"{status}.Production"),
        selected,
        n.variable(f"{status}.PumpPermissive"),
        n.variable("PumpTripLatch"),
        negated=(3,),
    )
    n.assign_bool("PumpRequest", request)
    networks.append(n)

    n = new_network("Pump pulse output", "Gera um pulso de alternância somente quando a demanda muda.")
    pulse = n.or_(
        n.and_(n.variable("PumpRequest"), n.variable("LastPumpRequest"), negated=(1,)),
        n.and_(n.variable("PumpRequest"), n.variable("LastPumpRequest"), negated=(0,)),
    )
    n.assign_bool(f"{io}.BBA0001C_DO", pulse)
    n.assign_bool("LastPumpRequest", n.variable("PumpRequest"))
    networks.append(n)

    n = new_network("Simulated pump state", "Alterna o retorno simulado no pulso, desliga no trip e preserva-o fora da simulação.")
    toggled = n.or_(
        n.and_(n.variable(f"{io}.BBA0001C_DO"), n.variable(f"{sim}.PumpRunning"), negated=(1,)),
        n.and_(n.variable(f"{io}.BBA0001C_DO"), n.variable(f"{sim}.PumpRunning"), negated=(0,)),
    )
    simulated = n.and_(n.variable(f"{sim}.Enable"), toggled, n.variable("PumpTripLatch"), negated=(2,))
    preserved = n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{sim}.PumpRunning"), negated=(0,))
    n.assign_bool(f"{sim}.PumpRunning", n.or_(simulated, preserved))
    networks.append(n)

    n = new_network("Pump simulated feedback", "Copia o estado simulado para o retorno da bomba somente em simulação.")
    feedback = n.or_(
        n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{sim}.PumpRunning")),
        n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{io}.BBA0001R_DI"), negated=(0,)),
    )
    n.assign_bool(f"{io}.BBA0001R_DI", feedback)
    networks.append(n)

    n = new_network("FC2 forced manual", "Força FC-0002 em manual enquanto a bomba estiver parada, salvo bypass.")
    forced = n.and_(n.variable(f"{io}.BBA0001R_DI"), n.variable(f"{bp}.FC2PumpOff"), negated=(0, 1))
    n.assign_bool(f"{status}.FC2ForcedManual", forced)
    n.assign_bool(
        f"{op}.FC2Auto",
        n.and_(n.variable(f"{op}.FC2Auto"), n.variable(f"{status}.FC2ForcedManual"), negated=(1,)),
    )
    networks.append(n)

    n = new_network("Pump speed command", "Seleciona referência manual ou automática e zera com a bomba parada.")
    n.assign_value("PumpSpeedCommand", n.variable(f"{op}.PumpManualSpeedPercent"))
    auto_enable = n.and_(n.variable(f"{io}.BBA0001R_DI"), n.variable(f"{op}.FC2Auto"))
    auto_speed = n.value_expr("Div", n.variable(f"{op}.OutletFlowSP_m3h"), n.constant("Real", "5.0"), enable=auto_enable)
    n.wire([auto_speed, ("ident", n.target("PumpSpeedCommand"), None)])
    n.assign_value("PumpSpeedCommand", n.constant("Real", "0.0"), enable=n.and_(n.variable(f"{io}.BBA0001R_DI"), negated=(0,)))
    networks.append(n)

    n = new_network("Pump speed output", "Limita e transfere a referência de velocidade para BBA-0001.")
    n.clamp("PumpSpeedCommand", "0.0", "100.0")
    n.assign_value(f"{io}.BBA0001S_AO", n.variable("PumpSpeedCommand"))
    networks.append(n)

    n = new_network("Simulated flows", "Calcula vazões de entrada e saída do modelo simples da planta.")
    sim_enabled = n.variable(f"{sim}.Enable")
    inlet = n.value_expr("Mul", n.variable(f"{io}.FV0001_AO"), n.constant("Real", "5.0"), enable=sim_enabled)
    n.wire([inlet, ("ident", n.target(f"{io}.FT0001_AI"), None)])
    n.assign_value(f"{io}.FT0002_AI", n.constant("Real", "0.0"), enable=n.variable(f"{sim}.Enable"))
    outlet_enable = n.and_(n.variable(f"{sim}.Enable"), n.variable(f"{sim}.PumpRunning"), n.variable(f"{io}.ZSH0001_DI"))
    outlet = n.value_expr("Mul", n.variable(f"{io}.BBA0001S_AO"), n.constant("Real", "5.0"), enable=outlet_enable)
    n.wire([outlet, ("ident", n.target(f"{io}.FT0002_AI"), None)])
    networks.append(n)

    n = new_network("Tank flow difference", "Calcula a diferença entre vazões durante a simulação.")
    sim_enabled = n.variable(f"{sim}.Enable")
    difference = n.value_expr("Sub", n.variable(f"{io}.FT0001_AI"), n.variable(f"{io}.FT0002_AI"), enable=sim_enabled)
    n.wire([difference, ("ident", n.target("FlowDifference"), None)])
    networks.append(n)

    n = new_network("Tank level delta", "Converte a diferença de vazão em incremento de nível.")
    delta = n.value_expr("Mul", n.variable("FlowDifference"), n.variable(f"{sim}.GainPerScan"), enable=n.variable(f"{sim}.Enable"))
    n.wire([delta, ("ident", n.target("FlowDifference"), None)])
    networks.append(n)

    n = new_network("Tank model", "Integra o incremento calculado no nível do tanque.")
    level = n.value_expr("Add", n.variable(f"{sim}.TankLevelPercent"), n.variable("FlowDifference"), enable=n.variable(f"{sim}.Enable"))
    n.wire([level, ("ident", n.target(f"{sim}.TankLevelPercent"), None)])
    networks.append(n)

    n = new_network("Tank level limits", "Limita o nível simulado a 0..100% e atualiza o transmissor.")
    n.clamp(f"{sim}.TankLevelPercent", "0.0", "100.0")
    n.assign_value(f"{io}.LT0001_AI", n.variable(f"{sim}.TankLevelPercent"), enable=n.variable(f"{sim}.Enable"))
    networks.append(n)

    n = new_network("Status", "Publica intertravamentos, trips, demandas e falha geral para a HMI.")
    n.assign_bool(f"{status}.FC1Interlocked", n.variable("FC1HighHighLatch"))
    n.assign_bool(f"{status}.PumpTrip", n.variable("PumpTripLatch"))
    n.assign_bool(f"{status}.XSTrip", n.variable("XSTripLatch"))
    n.assign_bool(f"{status}.PumpDemand", n.variable("PumpRequest"))
    n.assign_bool(f"{status}.XSDemand", n.variable("XSRequest"))
    n.assign_bool(
        f"{status}.FVOpen",
        n.compare("Ge", n.variable(f"{io}.FV0001_AO"), n.constant("Real", "0.1")),
    )
    n.assign_bool(f"{status}.Failure", n.or_(n.variable("PumpTripLatch"), n.variable("XSTripLatch")))
    networks.append(n)

    n = new_network("HMI process image", "Publica todos os estados e valores usados pelas 27 animacoes da tela em enderecos absolutos estaveis.")
    for target, source in (
        ("HMI_Production", f"{status}.Production"),
        ("HMI_Standby", f"{status}.Standby"),
        ("PumpPermissive", f"{status}.PumpPermissive"),
        ("FV0001_Open", f"{status}.FVOpen"),
        ("BBA0001_Run", f"{io}.BBA0001R_DI"),
        ("SV0001_Open", f"{io}.SV0001_DO"),
        ("ZSH0001", f"{io}.ZSH0001_DI"),
        ("ZSL0001", f"{io}.ZSL0001_DI"),
        ("FAH0001", f"{alarm}.FAH0001"),
        ("FALL0001", f"{alarm}.FALL0001"),
        ("LAHH0001", f"{alarm}.LAHH0001"),
        ("LAH0001", f"{alarm}.LAH0001"),
        ("LAL0001", f"{alarm}.LAL0001"),
        ("LALL0001", f"{alarm}.LALL0001"),
        ("FC1_Interlock", f"{status}.FC1Interlocked"),
        ("FC2_ForcedManual", f"{status}.FC2ForcedManual"),
        ("PumpTrip", f"{status}.PumpTrip"),
        ("XSTrip", f"{status}.XSTrip"),
    ):
        n.assign_bool(target, n.variable(source))
    for target, source in (
        ("LevelPercent", f"{io}.LT0001_AI"),
        ("FT0001_m3h", f"{io}.FT0001_AI"),
        ("FT0002_m3h", f"{io}.FT0002_AI"),
        ("LevelSPPercent", f"{op}.LevelControlSPPercent"),
        ("FlowSP_m3h", f"{op}.OutletFlowSP_m3h"),
        ("PumpSpeedPercent", f"{io}.BBA0001S_AO"),
    ):
        n.assign_value(target, n.variable(source))
    networks.append(n)

    return networks


def write_xml(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text.replace("\r\n", "\n").replace("\n", "\r\n"), encoding="utf-8", newline="")


def generate_probes(output_dir: Path) -> list[Path]:
    generated: list[Path] = []
    operations = ["Ge", "Le", "Eq", "Add", "Sub", "Mul", "Div"]
    for index, operation in enumerate(operations, start=20):
        network = Network(title=operation, comment=f"Native FBD probe for {operation}")
        in1 = network.variable("In1")
        in2 = network.variable("In2")
        if operation in {"Ge", "Le", "Eq"}:
            network.assign_bool("OutBool", network.compare(operation, in1, in2))
            outputs = [("OutBool", "Bool")]
        else:
            result = network.value_expr(operation, in1, in2)
            network.wire([result, ("ident", network.target("OutReal"), None)])
            outputs = [("OutReal", "Real")]
        path = output_dir / f"FBD_Probe_{operation}.xml"
        write_xml(path, block_xml("FC", f"FBD_Probe_{operation}", index, fc_interface([("In1", "Real"), ("In2", "Real")], outputs), [network]))
        generated.append(path)

    limit = Network(title="Limit", comment="Native FBD probe for Limit")
    limit.limit("OutReal", limit.variable("Minimum"), limit.variable("Value"), limit.variable("Maximum"))
    path = output_dir / "FBD_Probe_Limit.xml"
    write_xml(path, block_xml("FC", "FBD_Probe_Limit", 27, fc_interface([("Minimum", "Real"), ("Value", "Real"), ("Maximum", "Real")], [("OutReal", "Real")]), [limit]))
    generated.append(path)

    call = Network(title="Call", comment="Native FBD FB call probe")
    call.call_fb("FB_TankStage1", "DB_FB_TankStage1")
    path = output_dir / "FBD_Probe_Call.xml"
    write_xml(path, block_xml("FC", "FBD_Probe_Call", 28, fc_interface([], []), [call]))
    generated.append(path)

    return generated


def generate_final(output_dir: Path) -> list[Path]:
    statics = [
        ("LastPumpRequest", "Bool"),
        ("FC1HighHighLatch", "Bool"),
        ("PumpTripLatch", "Bool"),
        ("XSTripLatch", "Bool"),
        ("AutoPumpDemand", "Bool"),
        ("AutoXSDemand", "Bool"),
        ("HmiInitialized", "Bool"),
    ]
    temps = [
        ("LevelPV", "Real"),
        ("InletFlowPV", "Real"),
        ("OutletFlowPV", "Real"),
        ("FVCommand", "Real"),
        ("PumpSpeedCommand", "Real"),
        ("PumpRequest", "Bool"),
        ("XSRequest", "Bool"),
        ("PumpTripCause", "Bool"),
        ("XSTripCause", "Bool"),
        ("FlowDifference", "Real"),
    ]
    networks = generate_tank_networks()
    paths: list[Path] = []

    validation = output_dir / "FB_TankStage1_FBD_Validation.xml"
    write_xml(validation, block_xml("FB", "FB_TankStage1_FBD_Validation", 30, fb_interface(statics, temps), networks))
    paths.append(validation)

    final_fb = output_dir / "FB_TankStage1.xml"
    write_xml(final_fb, block_xml("FB", "FB_TankStage1", 1, fb_interface(statics, temps), networks))
    paths.append(final_fb)

    main_network = Network(title="Tank stage 1", comment="Executes the complete stage-1 tank control in native FBD.")
    main_network.call_fb("FB_TankStage1", "DB_FB_TankStage1")
    main_ob = output_dir / "Main.xml"
    write_xml(main_ob, block_xml("OB", "Main", 1, ob_interface(), [main_network], "ProgramCycle"))
    paths.append(main_ob)
    return paths


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--probes", action="store_true")
    group.add_argument("--final", action="store_true")
    args = parser.parse_args()
    paths = generate_probes(args.output_dir.resolve()) if args.probes else generate_final(args.output_dir.resolve())
    for path in paths:
        print(path)


if __name__ == "__main__":
    main()
