# Geração de telas WinCC Unified

## Ferramentas

- `CreateUnifiedShapes` / `CreateUnifiedShapesFromFile`: objetos nativos, a partir de uma lista ou de um
  arquivo JSON.
- `CreateUnifiedTags` / `CreateUnifiedTagsFromFile` (CSV) / `DeleteUnifiedTags`.
- `CreateUnifiedDynamizations`: mapeia uma propriedade a uma tag, com vários estados.
- `DeleteUnifiedShapes`, `DeleteUnifiedScreen`, `DeleteUnifiedScreenIfExists`.
- `ListUnifiedScreens`, `InspectUnifiedReferenceScreen`: conferência sem alterar nada.

Nada é salvo automaticamente. O lote de formas mantém as que foram criadas e informa as que falharam;
o lote só está completo quando `failedCount == 0`. Tags e animações são aplicadas por inteiro ou não são
aplicadas.

## Formas

Cores em `#RRGGBB`. Os nomes precisam ser únicos na tela.

| `type` | Campos obrigatórios | Estilo opcional |
| --- | --- | --- |
| `Line` | `x1`, `y1`, `x2`, `y2` | `lineColor`, `lineWidth` |
| `Rectangle` | `left`, `top`, `width`, `height` | `borderColor`, `backColor`, `alternateBackColor`, `borderWidth`, `showFillLevel`, `fillLevel`, `fillDirection` |
| `Ellipse` | `centerX`, `centerY`, `radiusX`, `radiusY` | `borderColor`, `backColor`, `borderWidth` |
| `Circle` | `centerX`, `centerY`, `radius` | `borderColor`, `backColor`, `borderWidth` |
| `Polyline` | pelo menos dois pontos `{x,y}` | `lineColor`, `lineWidth` |
| `Polygon` | pelo menos três pontos `{x,y}` | `borderColor`, `backColor`, `borderWidth` |
| `Text` | `left`, `top`, `width`, `height` | `text`, `foreColor`, `fontSize`, `fontWeight`, `textAlignment` |
| `IOField` | `left`, `top`, `width`, `height` | `text`, cores, borda e fonte |

O polígono é fechado pelo WinCC; não repita o primeiro ponto.

## Limites conhecidos

- **Linhas e polígonos com muitos vértices.** Em telas grandes, a API já perdeu ou reordenou vértices. A
  ferramenta relê a geometria e informa a falha. A gravação foi validada em tela pequena, com linhas de
  até 5 pontos e polígonos de até 6; em telas com muitos objetos, ainda não.
- Prefira formas sem lista de pontos quando possível: `Rectangle` para traços horizontais e verticais,
  `Circle` e `Ellipse` em vez de polígonos facetados.
- Texto estático em `HmiText` pode retornar `invalid format`; confira no projeto de destino.
- `CompileSoftware` compila o painel inteiro, pois a API não compila o software Unified isoladamente.
- As animações não foram validadas em Runtime.

## Antes de substituir ou salvar

1. Crie os objetos novos **antes** de apagar os antigos.
2. Confira com `InspectUnifiedReferenceScreen`: nomes, tipos, posições e pontos.
3. Abra a tela no TIA Portal e confira visualmente.
4. Salve com `SaveProject`. Fechar sem salvar descarta todas as alterações.

Para lotes muito longos, `tools/tia_mcp_batch_runner.py` executa os arquivos de chamadas em uma única
sessão, com registro do que já terminou. Se uma chamada for interrompida, confira a tela antes de repetir.
