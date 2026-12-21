# Método validado de edição WinCC Unified via Openness

Atualizado em: 01/08/2026  
Alvo atual: TIA Portal/WinCC Unified V21  
Transporte: MCP por `stdio`

## 1. Escopo

Este documento descreve o caminho que foi efetivamente usado para criar telas
editáveis no WinCC Unified com objetos nativos. Ele não se aplica ao WinCC RT
Professional clássico e não declara o fluxo legado `CreateUnifiedScreenFromPlan`
como pronto.

O caminho migrado usa diretamente os tipos públicos do V21:

- `HmiLine`
- `HmiRectangle`
- `HmiEllipse`
- `HmiCircle`
- `HmiPolyline`
- `HmiPolygon`
- `HmiText` (objeto cria; texto não vazio ainda falha neste ambiente)
- `HmiIOField`

## 2. Regras antes de conectar

1. Identificar o arquivo `.ap21` de uma cópia descartável.
2. Manter o projeto original fechado.
3. Confirmar que o caminho retornado por `ConnectToProject` é exatamente o caminho
   autorizado.
4. Usar um único escritor Openness por projeto.
5. Não salvar antes da validação estrutural e visual.
6. Não compilar HMI nem iniciar Runtime sem autorização específica.

## 3. Componentes do repositório

Servidor:

- `src/TiaMcpServer/Siemens/Unified/UnifiedShapeService.cs`
- `src/TiaMcpServer/ModelContextProtocol/UnifiedShapeTools.cs`
- `src/TiaMcpServer/Models/Unified/UnifiedShapeModels.cs`

Cliente e execução:

- `tools/tia_mcp_client.py`: uma lista pequena de chamadas em uma sessão.
- `tools/tia_mcp_batch_runner.py`: lotes longos, uma conexão e checkpoints.

Exemplo vetorial validado:

- `tools/generate_ship_tiago_svg.py`
- `tools/generate_ship_tiago_painted.py`
- `tools/make_ship_tiago_painted_batch_calls.py`
- `tools/validate_ship_tiago_painted.py`

## 4. Ferramentas MCP

Leitura:

- `ListTiaPortalProcesses`
- `ConnectToProject`
- `ListUnifiedHmiDevices`
- `ListUnifiedScreens`
- `InspectUnifiedReferenceScreen`
- `ListUnifiedFaceplateTypes`

Escrita controlada:

- `CreateUnifiedShapes`
- `DeleteUnifiedShapes`
- `DeleteUnifiedScreen`
- `DeleteUnifiedScreenIfExists`
- `CreateUnifiedTags`
- `DeleteUnifiedTags`
- `CreateUnifiedDynamizations`
- `SaveProject`

`CreateUnifiedShapes` não salva nem compila. Nomes vazios, duplicados no lote ou já
existentes na tela são rejeitados antes da criação do primeiro novo objeto.

## 5. Formato de shapes

Exemplo de chamada:

```json
{
  "name": "CreateUnifiedShapes",
  "arguments": {
    "hmiDeviceName": "RT",
    "screenName": "Tela_Teste",
    "createScreenIfMissing": true,
    "screenWidth": 1920,
    "screenHeight": 1080,
    "screenBackColor": "#D0D2D3",
    "shapes": [
      {
        "type": "Polyline",
        "name": "PIPE_0001",
        "points": [{"x": 100, "y": 100}, {"x":
         250, "y": 100}],
        "lineColor": "#454A52",
        "lineWidth": 2
      }
    ]
  }
}
```

Campos suportados:

| Tipo | Obrigatórios | Opcionais |
|---|---|---|
| `Line` | `x1,y1,x2,y2` | `lineColor,lineWidth` |
| `Rectangle` | `left,top,width,height` | cores, borda, `alternateBackColor`, `showFillLevel`, `fillLevel`, `fillDirection` |
| `Ellipse` | `centerX,centerY,radiusX,radiusY` | `borderColor,backColor,borderWidth` |
| `Circle` | `centerX,centerY,radius` | `borderColor,backColor,borderWidth` |
| `Polyline` | `points` com pelo menos 2 pontos | `lineColor,lineWidth` |
| `Polygon` | `points` com pelo menos 3 pontos | `borderColor,backColor,borderWidth` |
| `Text` | `left,top,width,height` | texto, cor e propriedades de fonte/alinhamento |
| `IOField` | `left,top,width,height` | tag, cores, borda e propriedades de fonte |

O WinCC fecha o polígono; não é necessário repetir o primeiro ponto no final.

## 6. Geometria de linhas e objetos com pontos

### 6.1 `HmiLine`

`X1/Y1/X2/Y2` são coordenadas locais ao objeto. O serviço calcula a caixa global e
depois converte as extremidades:

```text
Left   = min(x1, x2)
Top    = min(y1, y2)
Width  = max(1, abs(x2 - x1))
Height = max(1, abs(y2 - y1))
Xlocal = Xglobal - Left
Ylocal = Yglobal - Top
```

### 6.2 `HmiPolyline` e `HmiPolygon`

O tratamento V21 substitui pontos padrão obrigatórios. Apenas anexar pontos gera diagonais a partir
da origem. O algoritmo validado é:

1. Calcular a caixa global usando todos os pontos.
2. Converter todos para coordenadas locais.
3. Usar uma âncora temporária `(0,0)` como primeiro ponto.
4. Reutilizar/criar os demais pontos na ordem original.
5. Excluir a âncora.
6. Definir `Left`, `Top`, `Width` e `Height` finais.

Esse método foi verificado com um polígono cujo mínimo aparecia no último ponto e
depois em 1.074 objetos reais: nenhuma diferença de caixa ou coordenada.

## 7. Lotes longos e retomada segura

Gere os arquivos:

```powershell
python .\tools\make_ship_tiago_painted_batch_calls.py `
  --project C:\CAMINHO\COPIA\Projeto.ap21 `
  --hmi-device RT
```

Revise sem conectar:

```powershell
python .\tools\tia_mcp_batch_runner.py `
  .\tmp\tiago_svg_painted_batches --plan-only
```

Execute:

```powershell
python .\tools\tia_mcp_batch_runner.py .\tmp\tiago_svg_painted_batches
```

O executor:

- inicia um único `TiaMcpServer.exe`;
- chama `ConnectToProject` uma vez;
- grava `batch-runner-state.json` de forma atômica;
- marca o arquivo atual como `inFlight` antes da escrita;
- considera lote concluído somente com todos os itens bem-sucedidos;
- para em qualquer resultado parcial;
- nunca repete automaticamente um lote interrompido.

Se houver `inFlight`, primeiro inspecione a tela. Use `--resolve-inflight complete`
somente quando o lote inteiro estiver presente e `retry` somente quando nenhum nome
do lote existir. Estado parcial exige limpeza/reconciliação deliberada.

## 8. Limpeza repetível

Prefira:

```json
{
  "name": "DeleteUnifiedScreenIfExists",
  "arguments": {"hmiDeviceName": "RT", "screenName": "Tela_Teste"}
}
```

A ausência retorna `false` e não interrompe o restante do arquivo de chamadas.
`DeleteUnifiedScreen` continua disponível quando a ausência deve ser erro.

## 9. Tags e dinamizações

Tipos confirmados nesta instalação:

- funcionam: `Bool`, `Int`, `DInt`, `Word`;
- falharam: `Int16`, `Int32`, `UShort`, `Short`.

Em tabelas de mapeamento, `From` e `To` usam inteiros `0`/`1`, mesmo quando a tag é
`Bool`. `RangeType` é somente leitura.

Exemplo:

```json
{
  "name": "CreateUnifiedDynamizations",
  "arguments": {
    "hmiDeviceName": "RT",
    "screenName": "Tela_Teste",
    "dynamizations": [
      {
        "shapeName": "PUMP_01_BODY",
        "propertyName": "BackColor",
        "tagName": "PUMP_01_RUN",
        "valueToColor": {"0": "#A6A6A6", "1": "#FFFFFF"}
      }
    ]
  }
}
```

O vínculo foi confirmado pela API, mas ainda não por Runtime.

## 10. Gate de verificação e salvamento

1. `ListUnifiedScreens`: dimensões e quantidade exata de objetos.
2. `InspectUnifiedReferenceScreen`: nomes, tipos, caixas e pontos.
3. Comparação automática com o gerador.
4. Verificação de nomes duplicados e warnings.
5. Atualização/reabertura da aba no editor e inspeção visual.
6. `SaveProject` apenas depois dos cinco passos anteriores.

Não use apenas screenshot: o editor pode manter cache de uma aba já aberta. Não use
apenas a resposta MCP: um envelope normal pode conter `failedCount > 0`.

## 11. Paleta de operação normal

| Uso | Cor |
|---|---|
| Fundo profissional | `#D0D2D3` |
| Contorno principal | `#454A52` |
| Preenchimentos discretos | `#AFB7C7`, `#8592AB`, `#ADB6C7`, `#A7B0C1` |
| Equipamento operando, quando aplicável | branco |
| Equipamento parado, quando aplicável | cinza |
| Alarmes | cores saturadas reservadas exclusivamente ao estado anormal |

## 12. Limitações confirmadas

- Texto estático não vazio em `HmiText.Text` deve ser revalidado na instalação V21.
  A alternativa segura para rótulos estáticos é gerar glifos
  técnicos com `HmiPolyline` nativas.
- `HmiSoftware` não expôs um serviço público suportado de compilação Unified.
- Runtime/simulação e efeito visual das dinamizações não foram validados.
- Uma chamada de shapes não é uma transação do projeto. A validação prévia reduz o
  risco, mas uma exceção Siemens no meio exige inspeção/limpeza. Falhas por item agora
  tentam excluir o objeto parcial pelo nome.
- O fluxo `CreateUnifiedScreenFromPlan` continua experimental e não herda as
  garantias deste método.

## 13. Resultado de referência

Tela `Planta_Navio_ISA_SVG_Pintado`:

- 1920×1080;
- 308 `HmiPolygon`;
- 766 `HmiPolyline`;
- 1.074 objetos;
- 7.799 pontos;
- zero nomes duplicados;
- zero diferenças geométricas;
- projeto descartável salvo somente após validação.

Detalhes e evidências: `docs/CONTINUOUS_LEARNING.md` e
`ESTADO_PAUSA_DESENHO_TIAGO_SVG.txt`.

Tela `TQ0001_Etapa1` no alvo MTP1000 Unified Basic:

- 1280×800;
- 1.045 objetos nativos, incluindo 983 `HmiPolyline`;
- 24 tags internas;
- 27 dinamizações confirmadas pela API;
- tanque com `FillLevel` direto por tag;
- zero falhas no lote final e `SaveProject` confirmado.
