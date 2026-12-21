# Tanque do Vitin — Etapa 1

Artefatos de implementação da Etapa 1 do documento `Tanque do Vitin 1.pdf`.
A Etapa 2, com dois tanques, permanece deliberadamente fora deste exemplo.

> AÇÃO MANUAL NECESSÁRIA: este exemplo registra uma validação histórica em V20.
> Migre uma cópia do projeto pelo TIA Portal V21 antes de usar os geradores atuais.

## Alvo materializado

- TIA Portal V20
- CPU: S7-1500 CPU 1511-1 PN
- Artigo: `6ES7 511-1AL03-0AB0`
- Firmware: V3.1
- TypeIdentifier: `OrderNumber:6ES7 511-1AL03-0AB0/V3.1`
- Software PLC: `PLC_Tank_Stage1`
- Simulação prevista: S7-PLCSIM V20

O PLC foi criado, compilado e salvo no backup descartável
`Tanque_do_Vitin_Etapa1.ap20` em 03/08/2026.

## Arquivos

- `REQUISITOS_ETAPA1.md`: interpretação verificável do documento.
- `Tanque_do_Vitin_Etapa1.scl`: DB global, FB, DB de instância e OB cíclico.

## Blocos gerados

- `DB_TankStage1` — DB1
- `FB_TankStage1` — FB1, SCL
- `DB_FB_TankStage1` — DB2 de instância
- `OB_TankStage1` — OB123, SCL, ciclo de programa

A CPU cria automaticamente um `Main` vazio como OB1. Para não apagar nem colidir
com esse bloco padrão, a fonte usa `OB_TankStage1` como segundo OB de ciclo. Ele chama
`DB_FB_TankStage1`, que executa `FB_TankStage1` a cada ciclo.

## Validação registrada

1. fonte estática: 357 linhas, BOM UTF-8 e CRLF, zero falhas;
2. geração: quatro objetos, sem falha;
3. compilação do software `PLC_Tank_Stage1`: sucesso;
4. pós-compilação: todos os cinco blocos do software com `IsConsistent = true`;
5. projeto salvo somente depois dessas verificações.

PLCSIM e download não foram executados nesta etapa.
