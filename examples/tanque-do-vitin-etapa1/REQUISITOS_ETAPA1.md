# Requisitos implementados — Etapa 1

Fonte: `Tanque do Vitin 1.pdf`, páginas 3 a 7, incluindo o fluxograma da página 7.

## Processo

O sistema controla o nível do tanque TQ-0001, de 100 m³:

1. água entra por FV-0001;
2. FT-0001 mede a vazão de entrada e FC-0001 comanda FV-0001;
3. LT/LI-0001 mede e indica o nível;
4. BBA-0001 transfere água para a saída;
5. FC-0002 define a referência de velocidade da bomba e FT-0002 mede a vazão;
6. XS-0001/SV-0001 isola a saída e possui ZSH-0001/ZSL-0001;
7. TQ-0002 é apenas o destino externo nesta etapa, sem lógica própria.

## Sinais

| Tag do documento | Tipo | Faixa | Variável no DB |
|---|---:|---:|---|
| FT-0001 | AI | 0–500 m³/h | `IO.FT0001_AI` |
| FV-0001 | AO | 0–100 % | `IO.FV0001_AO` |
| LT-0001 | AI | 0–100 % | `IO.LT0001_AI` |
| FT-0002 | AI | 0–500 m³/h | `IO.FT0002_AI` |
| BBA-0001C | DO pulsado | 0/1 | `IO.BBA0001C_DO` |
| BBA-0001R | DI | 0/1 | `IO.BBA0001R_DI` |
| BBA-0001S | AO | 0–100 % | `IO.BBA0001S_AO` |
| SV-0001 | DO | 0/1 | `IO.SV0001_DO` |
| ZSH-0001 | DI | 0/1 | `IO.ZSH0001_DI` |
| ZSL-0001 | DI | 0/1 | `IO.ZSL0001_DI` |

## Alarmes

- FAH-0001: FT-0001 ≥ 450 m³/h.
- FALL-0001: FT-0001 ≤ 50 m³/h durante PRODUÇÃO.
- LAHH-0001: nível ≥ 95 %.
- LAH-0001: nível ≥ 90 %.
- LAL-0001: nível ≤ 20 %.
- LALL-0001: nível ≤ 10 %.

## Intertravamentos e permissivos

- LAHH-0001 fecha FV-0001 e mantém o bloqueio até o nível ficar abaixo do setpoint
  de nível do operador.
- FC-0002 é forçado para MANUAL e bloqueado enquanto a bomba está desligada.
- BBA-0001 desliga e trava se XS-0001 fechar com a bomba ligada ou em LALL-0001.
- XS-0001 fecha e trava em LALL-0001.
- A bomba só pode ligar com ZSH-0001 ativo e nível maior ou igual ao setpoint de
  partida definido pelo operador.
- Cada causa possui bypass explícito no grupo `Bypass`.
- Trips são memorizados e exigem `Operator.ResetTrips` depois de a causa desaparecer
  ou ser bypassada.

## Modos e estados

- Estado 0: STAND-BY. Bomba desligada, XS-0001 fechada e somente FV-0001 pode ser
  operada em manual.
- Estado 1: PRODUÇÃO. Na entrada do estado, todos os equipamentos vão para AUTO.
  Depois disso, o operador pode selecionar manual/automático individualmente.
- BBA-0001 e XS-0001 ligam/abrem automaticamente ao atingir o setpoint de partida e
  desligam/fecham em LAL-0001.
- O comando único BBA-0001C é um pulso de alternância nas transições ligar/desligar.

## Decisões de engenharia explícitas

- FC-0001 foi interpretado conforme o texto: em AUTO usa o erro entre nível desejado
  e nível medido para gerar a abertura de FV-0001 por ganho proporcional ajustável.
- FC-0002 usa referência direta `SP/5` no simulador, pois o documento não fornece
  sintonia PID nem dinâmica do acionamento.
- O alarme de baixa vazão é habilitado somente em PRODUÇÃO para evitar alarme
  permanente no STAND-BY.
- O simulador interno usa ganho por ciclo ajustável, não tempo real garantido. Ele é
  suficiente para testes funcionais em PLCSIM e pode ser desabilitado para I/O real.

