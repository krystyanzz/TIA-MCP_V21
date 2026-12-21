# Engenharia por planilha no TIA V21

Em 18/12/2026, uma nova sessão nativa do Codex carregou 112 ferramentas do servidor tia em Release. O teste usou exclusivamente Project1.ap21 no PID 4212.

## Como usar

1. Faça uma cópia do [modelo XLSX](../output/engenharia18/Modelo_Engenharia.xlsx). Preserve os cabeçalhos e use valores literais. Tanto texto inline quanto strings compartilhadas foram testados e produziram o mesmo plano.
2. Confira o caminho com GetProjectDetails e o processo com ListTiaPortalProcesses. Exemplo dos argumentos comuns para o laboratório, com o caminho da planilha ajustado à sua pasta.

```json
{
  "expectedProjectPath": "C:\\Users\\AUT-005273\\Desktop\\Project1\\Project1.ap21",
  "softwarePath": "StationV4/LabV4",
  "hmiDeviceName": "HMI_Lab",
  "workbookPath": "C:\\Lab\\Modelo_Engenharia.xlsx"
}
```

3. Execute cada ferramenta sem applyPlan para a prévia. Revise selected, existing, errors, sources e truth quando aplicáveis. Para aplicar, repita a chamada com applyPlan igual ao planId revisado daquela seção. Comece pelas tags. Após interrupção, releia antes de decidir sobre nova tentativa.
4. Use ImportEngineeringSpreadsheet com inspectOnly=true para conferir as referências no projeto. Compare os valores retornados com a planilha, compile e inspecione a tela antes de salvar separadamente. Esta opção verifica presença e propriedades, sem demonstrar operação em Runtime.

## Resultados por ferramenta

| Ferramenta | Resultado no laboratório |
| --- | --- |
| ImportEngineeringSpreadsheet | TagsPLC e TagsHMI criaram três tags cada. A nova prévia reconheceu as seis existentes. |
| GenerateAnalogScaling | Escalas gerou a FC ScaleTank18. Converte 0–27648 em 0–100%, com saturação e diagnóstico. UseCustomRange seleciona os limites alternativos. Os limites padrão ficam no corpo da FC para persistirem após importação. |
| CreateUnifiedAlarms | Alarmes criou AlarmPump18 em Fault18 e AlarmLevel18 com limite superior de 90 em Level18. Ambos da classe Warning. Textos e condições conferidos. |
| GenerateUnifiedTrends | Tendencias criou TankLog18, ciclo de 1 s e retenção de sete dias. A tela TrendTank18 contém um controle com duas curvas históricas, Level18 (%) e Raw18 (raw), com escalas independentes. |
| GenerateMotorControl | Equipamentos gerou o FB Pump18 de partida direta. Parada prioritária, permissivo, supervisão de retorno, tempo por ciclo em ms e rearme sem nova partida automática. |
| GenerateCauseAndEffect | Matriz gerou a FC Matrix18 com três relações. LevelHigh ou PumpFault ativa StopFill. PumpFault ativa também Indication. A tabela verdade registra as linhas de origem. |

## Limites de aplicação

- No exemplo, tags internas da IHM e marcas do PLC são independentes. O vínculo externo exige conexão existente e referência explícita, caminho ainda sem teste no painel. Marcas %M aceitam Bool, Int, Word, DInt e Real. DBs e UDTs estão reservados e não são aplicados.
- Alarmes digitais usam Bool e limite vazio. Alto e Baixo usam Real. Histerese diferente de zero é recusada. A tela admite até quatro áreas. O parâmetro storageDevice do histórico não altera o destino global do painel.
- No laboratório, ajustei manualmente HMI_Lab → Runtime settings → Storage system → Main database location for tag logging de Off para SD-X51. A API usada no V21 não expôs esse ajuste. Verifique a mídia no painel antes de usar. Nenhuma coleta foi executada.
- Motor e bomba usam o mesmo comando de partida direta e retorno de marcha. Uma bomba pode exigir permissivos de nível e pressão fornecidos pelo chamador. Uma válvula exigiria comandos de abrir e fechar intertravados, dois fins de curso e temporizações próprias. Essa variante ainda não foi implementada.
- A matriz usa OR ativo em nível alto, com até dez causas e 64 efeitos. Os blocos são de laboratório, sem chamada cíclica criada, vínculo com saídas físicas ou função de segurança.

## Verificação

Foram recusados nome repetido, sobreposição de memória, intervalo inválido, tag de alarme inexistente e conflito de ações. Novas prévias detectaram os blocos, alarmes e histórico já criados.

Após SaveProject, CloseProject e OpenProject, os 15 registros das sete abas ficaram idênticos. LabStatus e LabRepair conservaram três e dois objetos respectivamente antes do salvamento. O PLC recompilou sem erros ou avisos. A IHM manteve os dois erros iniciais de senha, por divergencia na confirmacao e descumprimento da politica de complexidade. A compilacao da IHM segue bloqueada.

O script `py output/engenharia18/final/check_logic.py` verificou um subconjunto do código exportado pelo TIA. Passaram sete casos de escala, quatro combinações da matriz e 18 ciclos de motor, incluindo falha de retorno e perda de permissivo. Sem PLCSIM, Runtime, download ou alteração de credenciais.
