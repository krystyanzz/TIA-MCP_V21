# Geração de telas WinCC Unified

## Ferramentas

- `CreateUnifiedShapes` / `CreateUnifiedShapesFromFile`: objetos nativos, a partir de uma lista ou de um
  arquivo JSON.
- `CreateUnifiedTags` / `CreateUnifiedTagsFromFile` (CSV) / `DeleteUnifiedTags`.
- `CreateUnifiedDynamizations`: mapeia uma propriedade a uma tag, com vários estados.
- `DeleteUnifiedShapes`, `DeleteUnifiedScreen`, `DeleteUnifiedScreenIfExists`.
- `ListUnifiedScreens`, `InspectUnifiedReferenceScreen`: conferência sem alterar nada.

`CreateUnifiedScreenFromPlan` não é mais oferecida: não conseguia criar itens de tela na API do V21.

Nada é salvo automaticamente. O lote de formas mantém as que deram certo e informa as que falharam;
tags e animações são aplicadas por inteiro ou não são aplicadas. Um lote só teve sucesso quando
`failedCount == 0`.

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

- **Linhas e polígonos com muitos vértices.** Em experiências anteriores, em telas grandes, a API perdia
  ou reordenava vértices. Hoje a ferramenta relê a geometria e reporta a falha. No teste mais recente,
  em tela pequena, linhas de 2, 3 e 5 pontos e polígonos de 4 e 6 pontos foram gravados corretamente.
  Em telas cheias isso não foi repetido.
- Prefira formas sem lista de pontos quando possível: `Rectangle` para traços horizontais e verticais,
  `Circle` e `Ellipse` em vez de polígonos facetados.
- Texto estático em `HmiText` já retornou `invalid format`; confira no seu projeto.
- A compilação do software Unified não é exposta pela API usada.
- Animações e Runtime não foram testados em execução.

## Antes de substituir ou salvar

1. Crie os objetos novos **antes** de apagar os antigos.
2. Confira com `InspectUnifiedReferenceScreen`: nomes, tipos, posições e pontos.
3. Abra a tela no TIA Portal e confira visualmente.
4. Só então salve com `SaveProject`. Fechar sem salvar descarta tudo o que foi feito.

Para lotes muito longos, `tools/tia_mcp_batch_runner.py` executa os arquivos de chamadas em uma única
sessão, com registro do que já terminou. Se uma chamada for interrompida, confira a tela antes de repetir.
