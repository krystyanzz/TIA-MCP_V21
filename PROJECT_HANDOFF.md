# Project handoff — TIA Portal MCP Server

## Atualização operacional — 03/08/2026 14:12 -03:00

O projeto descartável `Tanque_do_Vitin_Etapa1.ap20`, confirmado pelo Openness no
TIA Portal PID 8128, foi convertido para lógica ativa integralmente em FBD nativo.
A árvore final do software `PLC_Tank_Stage1` contém somente:

- `Main` (OB1, FBD), com a chamada cíclica de `DB_FB_TankStage1`;
- `FB_TankStage1` (FB1, FBD), com 44 networks;
- `DB_TankStage1` (DB1, consistente);
- `DB_FB_TankStage1` (DB2, consistente).

O `OB_TankStage1` em SCL, a fonte externa `TankStage1_Source` e todos os blocos de
prova foram removidos. A fonte SCL do repositório permanece apenas como referência
histórica e não está importada nem executa no projeto. A compilação final terminou
com 0 erros e 0 avisos; os quatro blocos estão consistentes e o `SaveProject` foi
confirmado às 14:12:58 de 03/08/2026. PLCSIM e download não foram executados.

A conversão foi feita exclusivamente pela DLL pública do TIA Portal Openness V20,
com importação SimaticML/FlgNet; não houve edição por automação visual nem capturas
de tela. O gerador reproduzível está em `tools/generate_tank_stage1_fbd.py`.

Também foram adicionados `DeletePlcBlock` e `DeletePlcExternalSource`, e
`CompileSoftware` agora devolve contagens e mensagens detalhadas do compilador. O
último `build-v20.cmd` terminou com 0 erros e 0 avisos. Executável: 294.912 bytes,
SHA-256 `B7C1523EEF062DF0166C62280CEE93FC259FFD117BB00E06002072FBC7399578`.
Nenhum `dotnet test` foi executado nesta conversão.

Esta atualização prevalece sobre todas as afirmações históricas abaixo que dizem
que a CPU/blocos não existem, que a lógica ativa está em SCL ou que falta licença.

## Atualização operacional — 03/08/2026 12:37 -03:00

O backup descartável `Tanque_do_Vitin_Etapa1.ap20` agora contém uma CPU S7-1500
CPU 1511-1 PN V3.1 e o software `PLC_Tank_Stage1`. A fonte externa
`TankStage1_Source` gerou `DB_TankStage1`, `FB_TankStage1`,
`DB_FB_TankStage1` e `OB_TankStage1` (OB123). O `Main` vazio padrão foi preservado.
O software PLC compilou com sucesso, todos os cinco blocos ficaram consistentes e o
projeto foi salvo às 12:37 de 03/08/2026. PLCSIM/download não foram executados.

Esta atualização substitui as afirmações históricas abaixo sobre CPU ausente ou
licença STEP 7 indisponível.

Última atualização: 01/08/2026  
Repositório: `C:\Users\TIA\Desktop\TIA-MCP-main`  
Alvo: Windows, TIA Portal/WinCC Unified V20, .NET Framework 4.8  
Idioma preferencial do usuário: português do Brasil

## 1. Leitura obrigatória

Antes de agir, ler integralmente:

1. `AGENTS.md`
2. `ESTADO_ATUAL_APOS_REINICIO.txt`
3. este arquivo
4. `docs/UNIFIED_SCREEN_GENERATION.md`
5. `METODO_EDICAO_WINCC_UNIFIED_OPENNESS.md`
6. `docs/CONTINUOUS_LEARNING.md`
7. o arquivo de estado específico da tarefa, quando existir

O estado mais recente prevalece sobre documentos históricos. Um arquivo de handoff
não transfere autorização para conectar ou modificar um projeto; a ação atual do
usuário define o escopo.

## 2. Estado do ambiente

Este é o PC industrial real, não o antigo ambiente sem TIA.

- TIA Portal V20.0 e Openness V20 instalados.
- STEP 7, WinCC Professional ES e WinCC Unified ES detectados.
- Assemblies públicos V20 disponíveis em:
  `C:\Program Files\Siemens\Automation\Portal V20\PublicAPI\V20`.
- .NET Framework 4.8 e .NET SDK 8.0.423 instalados.
- Usuário/grupo `Siemens TIA Openness` já foram validados anteriormente.
- A cópia não possui `.git` funcional; `git status` falha porque não há repositório.
- Em 01/08/2026 14:31, o Portal principal era o PID 2832, com o projeto descartável
  `Tanque_do_Vitin_Etapa1.ap20` aberto e anunciado pelo Openness.
- Não havia `TiaMcpServer.exe`, Python de lote nem `testhost` ativo depois do
  salvamento final.
- O WinCC Unified ES permitiu criar e salvar o alvo MTP1000 Unified Basic. As
  tentativas de inserir S7-1500 e S7-1200 foram recusadas pelo TIA por ausência das
  licenças STEP 7 Professional e STEP 7 Basic, respectivamente.

## 3. Build atual

Comando:

```powershell
.\build-v20.cmd
```

Último resultado em 01/08/2026:

- Release `net48` concluído.
- 0 erros.
- 0 avisos.
- O build não executa testes; o resultado dos testes autorizados está na seção 12.
- Nenhuma conexão ao TIA durante o build.

Executável:

```text
C:\Users\TIA\Desktop\TIA-MCP-main\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe
```

Tamanho: 259.584 bytes.  
SHA-256: `EAF6674C3000D0BCA59928FE1F50373AC542CB55049FC9CA9C2FD5D62929E5F5`

O aviso nullable antigo de `UnifiedScreenPlanValidator` foi corrigido.
`Openness.Initialize()` agora configura a versão e registra `Engineering.Resolver`
de forma idempotente, inclusive quando a biblioteca é hospedada pelo `vstest`.
`ConnectPortal()` também aceita seleção determinística pela variável de processo
`TIA_MCP_PORTAL_PROCESS_ID`; se o PID não existir, a conexão falha sem escolher outra
janela nem iniciar um Portal.

## 4. Projeto descartável atual — Tanque do Vitin, Etapa 1

Caminho criado e autorizado pelo usuário:

```text
C:\Users\TIA\Documents\Automation\Tanque_do_Vitin_Etapa1\Tanque_do_Vitin_Etapa1.ap20
```

Alvo HMI: `HMI_Tank_Stage1`, MTP1000 Unified Basic V20.  
Software WinCC Unified: `HMI_RT_1`.  
Tela: `TQ0001_Etapa1`, 1280×800, 1.045 objetos nativos.  
Dados: 24 tags internas e 27 dinamizações, todos confirmados sem falha.  
Último `SaveProject`: 01/08/2026 14:31:16 -03:00.

A lógica PLC da Etapa 1 está pronta como fonte externa SCL em
`examples\tanque-do-vitin-etapa1\Tanque_do_Vitin_Etapa1.scl`. O PLC não foi
materializado no projeto porque o TIA recusou a criação da CPU por licença; não
afirmar que os blocos foram compilados. A Etapa 2 foi excluída do escopo.

Esse caminho registra evidência, não autorização permanente. Confirmar novamente a
cópia descartável antes de outra escrita.

## 5. Telas históricas do projeto Modec

O projeto Modec usado anteriormente permanece histórico e não é o alvo atual:

```text
C:\Users\TIA\Documents\Automation\Modec_MV24_Alarm_System_V20_1\Modec_MV24_Alarm_System_V20_1.ap20
```

| Tela | Objetos |
|---|---:|
| `Screen_1` | 2 |
| `MV23_ER_PR_3D` | 186 |
| `Screen_2` | 0 |
| `Planta_Navio_ISA_2D` | 1.743 |
| `Planta_Navio_ISA_Profissional` | 359 |
| `Planta_Navio_ISA_Profissional_V2` | 600 |
| `Planta_Navio_ISA_SVG_Tiago` | 766 |
| `Planta_Navio_ISA_SVG_Pintado` | 1.074 |

`Planta_Navio_ISA_SVG_Tiago` reproduz as 766 trajetórias do SVG original com
5.724 pontos nativos. `Planta_Navio_ISA_SVG_Pintado` adiciona 308 polígonos de cor,
totalizando 1.074 objetos e 7.799 pontos. Ambas foram validadas por inspeção completa.

Último salvamento do projeto registrado: 31/07/2026 15:17:10 -03:00.

## 6. Caminho Unified validado

O caminho confiável para desenhos nativos é `CreateUnifiedShapes`, implementado com
tipos públicos Siemens em `UnifiedShapeService`.

Funcionalidade confirmada:

- criação de tela 1920×1080;
- `Line`, `Rectangle`, `Ellipse`, `Circle`, `Polyline` e `Polygon`;
- caixa e pontos locais corretos, inclusive mínimo tardio;
- fundo e cores estáticas;
- tags internas com tipos confirmados;
- dinamização de cor por tag confirmada pela API;
- listagem e inspeção de telas;
- exclusão de objetos/tela;
- salvamento explícito depois da validação.

Não confundir com `CreateUnifiedScreenFromPlan`, que continua experimental.

## 7. Correções técnicas consolidadas

### Projeto, catálogo e PLC

Foram adicionadas as ferramentas `GetProjectDetails`, `SearchHardwareCatalog`,
`CreateNewProject`, `CreatePlcDevice`, `CreateDeviceFromCatalog` e
`GeneratePlcBlocksFromScl`. O criador genérico foi necessário porque o mesmo caminho
de catálogo também cria painéis Unified; MTP1000 Unified é um alvo WinCC Unified de
painel, enquanto PC Runtime Unified exige uma estação PC e aplicação próprias.

`GeneratePlcBlocksFromScl` mantém a fonte externa somente quando a geração termina
sem erro. A fonte `Tanque_do_Vitin_Etapa1.scl` foi validada estaticamente, mas não foi
importada por ausência de uma CPU licenciada no projeto.

### Linhas

`HmiLine.X1/Y1/X2/Y2` são locais. O serviço calcula `Left/Top/Width/Height` e
converte as extremidades globais para locais.

### Polylines e polygons

O V20 cria pontos padrão obrigatórios. O algoritmo final cria uma âncora temporária
na origem local, preserva a ordem dos pontos, exclui a âncora e aplica a caixa final.
Sem isso aparecem diagonais espúrias.

### Pré-validação de lotes

Em 01/08/2026, `CreateUnifiedShapes` passou a rejeitar antes da mutação:

- nome vazio;
- nome duplicado no mesmo lote;
- nome já existente na tela.

O serviço registra progresso a cada dez objetos no `stderr`.

### Limpeza idempotente

Foi adicionada `DeleteUnifiedScreenIfExists`, que retorna `false` quando a tela não
existe. Isso evita que uma limpeza pare antes do alvo principal.

### Resultado parcial

`tools/tia_mcp_client.py` agora trata como falha qualquer lote com
`failedCount != 0` ou `succeededCount != requestedCount`.

## 8. Execução longa otimizada

`tools/tia_mcp_batch_runner.py`:

- usa um servidor MCP e uma conexão por sequência;
- valida que todos os arquivos apontam para o mesmo projeto;
- grava checkpoint atômico;
- marca `inFlight` antes da chamada;
- não repete automaticamente estado incerto;
- permite `--plan-only` sem iniciar servidor;
- exige resolução explícita de interrupção.

`tools/make_ship_tiago_painted_batch_calls.py` agora:

- aceita projeto, dispositivo, saída e tamanhos de lote por argumentos;
- usa 50 polígonos e 100 linhas por padrão;
- gera 15 checkpoints mais previsíveis;
- usa limpeza idempotente;
- grava `manifest.json` com hash, intervalos e contagens.

`run-mcp.cmd` agora inicia V20 com `--logging 1` e repassa argumentos adicionais por
`%*`; a limitação histórica de argumentos descartados foi removida.

## 9. Evidência da tela pintada

Fontes:

- geometria: `DESENHO TIAGO - 1.svg`;
- cores: `DESENHO TIAGO PINTADO - 1.svg`.

O SVG pintado contém um PNG embutido. Ele foi usado apenas como referência de
geração. Quatro regiões de cor foram traçadas como polígonos WinCC; nenhuma imagem
raster foi colocada na tela.

Resultado:

- 308 `HmiPolygon`;
- 766 `HmiPolyline`;
- 1.074 objetos;
- 7.799 pontos;
- zero nomes duplicados;
- zero diferenças de nome, tipo, caixa ou pontos;
- nenhum warning de inspeção.

Validador: `tools/validate_ship_tiago_painted.py`.

## 10. Limitações reais

- Texto estático não vazio em `HmiText.Text` retornou `invalid format` nesta
  instalação V20. Para a tela do tanque, toda tipografia estática foi convertida em
  983 `HmiPolyline` nativas; o desenho fica legível e editável sem depender de
  `HmiText`. O serviço também remove agora o objeto parcial quando uma criação falha.
- Não há licença STEP 7 Basic/Professional disponível para inserir uma CPU e gerar os
  blocos PLC neste projeto. A fonte SCL está completa, mas compilação e PLCSIM não
  foram executados.
- `HmiSoftware` não expôs um serviço público suportado de compilação Unified. A
  compilação permanece intencionalmente bloqueada.
- Runtime/simulação não foi validado; dinamizações foram confirmadas somente via API.
- `CreateUnifiedShapes` não é uma transação do projeto. Uma exceção Siemens no meio
  da chamada exige inspeção ou limpeza da tela descartável.
- `CreateUnifiedScreenFromPlan`: `SaveAs`, faceplate, grupos, compile, rollback e
  relatório de integridade ainda precisam de validação independente.

## 11. Procedimento recomendado

1. Confirmar cópia descartável e caminho exato.
2. Abrir uma única instância do projeto no TIA.
3. Fazer leitura: processo, projeto, dispositivos, telas.
4. Gerar arquivos e revisar `manifest.json`/`--plan-only`.
5. Limpar somente a tela-alvo descartável com operação idempotente.
6. Executar lotes com o runner e um único escritor.
7. Em interrupção, inspecionar antes de resolver `inFlight`.
8. Listar telas e exigir a contagem esperada.
9. Inspecionar e comparar todos os pontos.
10. Conferir visualmente a aba atualizada.
11. Salvar somente depois de tudo coincidir.

## 12. Testes

`dotnet test` nunca deve ser executado sem confirmação explícita do usuário. O build
do servidor não executa testes. Para solicitar validação completa, informar antes que
alguns testes dependem de TIA Portal, licenças e ativos locais.

Resultado autorizado de 01/08/2026:

- primeira execução completa: 119 descobertos, 9 aprovados e 110 falharam porque o
  host não resolvia `Siemens.Engineering.dll`;
- o bootstrap foi corrigido em `Openness.Initialize()`;
- a segunda execução completa avançou até iniciar um Portal filho, mas foi
  interrompida quando o usuário abriu outro backup; somente a árvore confirmada do
  teste foi encerrada, preservando o Portal do usuário;
- execução segura filtrada: 9 aprovados, 0 falhas, 0 ignorados;
- build Release após a correção: 0 erros e 0 avisos.

Validação direcionada posterior ao PID 4560:

- `Test1Portal`: 3/3 aprovados, com log confirmando attach ao PID 4560;
- `Test_20_GetProjects`: aprovado, mas retornou lista vazia;
- `TestOpenBackup`: falhou corretamente porque o PID 4560 não anuncia projeto aberto;
- a suíte ampla permaneceu dez minutos sem saída e foi encerrada por árvore de
  processos; os PIDs 4212 e 4560 foram preservados;
- conclusão: a segunda janela existe, mas o mesmo `.ap20` não está carregado nela.

A suíte completa usa os caminhos de `tests/TiaMcpServer.Test/Settings.cs` e pode
iniciar/conectar ao TIA. Não executá-la com um projeto de usuário aberto. Para os
testes puros:

```powershell
dotnet test --filter "FullyQualifiedName~TestUnifiedScreenPlanning"
```

## 13. Próximos trabalhos úteis

1. Investigar `HmiText.Text` com comparação entre objeto criado pela GUI e por API.
2. Adicionar rollback de lote ou reconciliação por nomes após falha intermediária.
3. Validar `DeleteUnifiedScreenIfExists`, pré-validação e logs em uma próxima tarefa
   de escrita autorizada numa tela descartável.
4. Validar dinamizações em Runtime quando houver licença/autorização.
5. Revisar ou retirar de exposição pública as promessas não implementadas do fluxo de
   plano.

## 14. Arquivos de referência

- `README.md`
- `docs/UNIFIED_SCREEN_GENERATION.md`
- `docs/CONTINUOUS_LEARNING.md`
- `METODO_EDICAO_WINCC_UNIFIED_OPENNESS.md`
- `ESTADO_ATUAL_APOS_REINICIO.txt`
- `ESTADO_PAUSA_DESENHO_TIAGO_SVG.txt`
- `output/pdf/Manual_Instalacao_TIA_MCP_V20.pdf`
