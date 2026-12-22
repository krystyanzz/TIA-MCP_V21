# Engenharia por planilha (TIA V21)

Modelos prontos:

- [Modelo_Engenharia.xlsx](../examples/planilhas/Modelo_Engenharia.xlsx): tags, escalas, alarmes,
  tendências, equipamentos e matriz causa e efeito.
- [Modelo_UDTs_DBs.xlsx](../examples/planilhas/Modelo_UDTs_DBs.xlsx): tipos de dados e blocos de dados,
  para `GeneratePlcDataBlocks`.

Preserve os cabeçalhos e use valores literais: fórmulas são recusadas.

## Ferramentas

| Ferramenta | Aba | O que cria |
| --- | --- | --- |
| `ImportEngineeringSpreadsheet` | `TagsPLC`, `TagsHMI` | Tags de memória do CLP e tags da IHM |
| `GenerateAnalogScaling` | `Escalas` | FCs SCL de escala |
| `CreateUnifiedAlarms` | `Alarmes` | Alarmes digitais e analógicos |
| `GenerateUnifiedTrends` | `Tendencias` | Histórico cíclico e telas de tendência |
| `GenerateMotorControl` | `Equipamentos` | FBs de partida direta |
| `GenerateCauseAndEffect` | `Matriz` | Tabela verdade e FCs SCL |
| `GeneratePlcDataBlocks` | `UDTs`, `DBs` | UDTs e DBs |

Todas recebem `expectedProjectPath` (caminho completo do `.ap21`), o CLP, a IHM quando aplicável e
`workbookPath`.

**Elas aplicam em uma única chamada.** Para só validar e ver o plano, use `previewOnly=true`. Se quiser
garantir que nada mudou entre a prévia e a aplicação, devolva o `planId` recebido em `applyPlan`.
Nada é salvo automaticamente. Depois, `ImportEngineeringSpreadsheet` com `inspectOnly=true` confere os
itens no projeto.

## Limites

- Marcas `%M` aceitam `Bool`, `Int`, `Word`, `DInt` e `Real`.
- Tags internas da IHM e marcas do CLP são independentes; o vínculo externo exige uma conexão existente.
- Alarmes digitais usam `Bool` e limite vazio; alto e baixo usam `Real`; histerese diferente de zero é
  recusada.
- A matriz é OR ativo em nível alto, com até dez causas e 64 efeitos.
- Os blocos gerados não são chamados em nenhum OB, não acionam saídas físicas e **não são funções de
  segurança**.
- Em `GeneratePlcDataBlocks`, use uma linha por campo. Tipos: `Bool`, `Int`, `DInt`, `UInt`, `UDInt`,
  `Real` e os UDTs da própria planilha. Deixe vazio o valor inicial de campos estruturados.
- O armazenamento do histórico precisa estar configurado no painel (Runtime settings); a API usada não
  expõe esse ajuste.
- A lógica gerada não foi testada em PLCSIM nem em Runtime.
