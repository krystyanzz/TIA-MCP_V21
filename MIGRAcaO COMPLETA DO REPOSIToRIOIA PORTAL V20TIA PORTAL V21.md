# MIGRAÇÃO COMPLETA DO REPOSITÓRIO — TIA PORTAL V20 → TIA PORTAL V21

Você é um engenheiro de software sênior especializado em Siemens TIA Portal Openness, C#/.NET, automação industrial e migração de aplicações entre versões do TIA Portal.

Sua tarefa é **migrar TODO este repositório do Siemens TIA Portal V20 / Openness V20 para Siemens TIA Portal V21 / Openness V21**, garantindo que o resultado fique funcional, compilável, coerente e sem dependências residuais desnecessárias do V20.

## OBJETIVO PRINCIPAL

Ao término da tarefa, quero que este diretório esteja preparado para trabalhar com:

- Siemens TIA Portal V21
- TIA Portal Openness V21
- Microsoft .NET Framework 4.8
- novas assemblies modulares do Openness V21
- caminhos, configurações, scripts, documentação e código compatíveis com V21

NÃO faça apenas um Find/Replace de `V20` para `V21`.

O TIA Portal Openness V21 possui alterações estruturais incompatíveis com V20 e a migração precisa ser realizada de forma inteligente.

---

# 1. PRIMEIRO: FAÇA UMA AUDITORIA COMPLETA DO REPOSITÓRIO

Antes de modificar arquivos, faça uma varredura recursiva em TODO o diretório.

Procure referências explícitas e implícitas relacionadas ao TIA Portal V20.

Pesquise, no mínimo, pelos termos:

```text
V20
v20
Portal V20
PortalV20
TIA Portal V20
TIA20
TIA_20
20.0
20.0.0.0
PublicAPI\V20
PublicAPI/V20
V20.AddIn
Siemens.Engineering
Siemens.Engineering.dll
Siemens.Engineering.Hmi.dll
Siemens.Engineering.AddIn.dll
Openness\20.0
Whitelist
.ap20
.zap20
```

Também procure:

- caminhos hardcoded;
- variáveis de ambiente;
- chaves de registro;
- scripts PowerShell;
- arquivos `.bat`;
- arquivos `.cmd`;
- arquivos `.ps1`;
- arquivos `.py`;
- arquivos `.cs`;
- arquivos `.csproj`;
- arquivos `.sln`;
- `app.config`;
- `web.config`;
- JSON;
- YAML;
- XML;
- TOML;
- Markdown;
- arquivos de configuração de MCP;
- arquivos de configuração do Codex;
- documentação;
- README;
- scripts de build;
- scripts de instalação;
- arquivos de deploy;
- testes;
- exemplos;
- launchers;
- assembly resolvers;
- loaders;
- caminhos para DLLs Siemens;
- constantes contendo número de versão;
- nomes de arquivos ou diretórios contendo `V20`.

Ignore como fonte de edição:

```text
.git/
bin/
obj/
.vs/
__pycache__/
cache/
temp/
tmp/
```

Porém, se algum desses diretórios revelar um problema importante de arquitetura, apenas reporte.

Antes de alterar qualquer coisa, entenda a arquitetura do projeto.

Identifique:

1. quais aplicações existem;
2. quais projetos `.csproj` existem;
3. quais deles usam TIA Portal Openness;
4. quais DLLs Siemens são utilizadas;
5. quais namespaces Siemens são utilizados;
6. se há STEP 7;
7. se há WinCC;
8. se há WinCC Unified;
9. se há Startdrive;
10. se há Safety;
11. se há Add-Ins;
12. se existe AssemblyResolve;
13. se existe resolução das DLLs pelo Registry;
14. se existem caminhos Siemens hardcoded;
15. se existem projetos `.ap20` ou archives `.zap20`;
16. quais partes precisam realmente ser migradas.

Não assuma que todas as ocorrências de `20` significam TIA Portal V20.

Só altere aquilo que estiver semanticamente relacionado ao TIA Portal/Openness V20.

---

# 2. PROTEÇÃO DO REPOSITÓRIO

Antes das alterações:

- execute `git status`, caso seja um repositório Git;
- identifique arquivos já modificados pelo usuário;
- NÃO descarte alterações existentes;
- NÃO sobrescreva trabalho não commitado;
- NÃO faça `git reset --hard`;
- NÃO faça operações destrutivas.

Se Git estiver disponível, utilize o diff durante toda a migração para revisar as alterações.

Não altere arquivos binários manualmente.

---

# 3. REGRA CRÍTICA: V21 NÃO É APENAS V20 RENOMEADO

Considere obrigatoriamente a nova arquitetura do TIA Portal Openness V21.

No V20 era comum existir:

```text
C:\Program Files\Siemens\Automation\Portal V20\PublicAPI\V20\
```

No V21, o caminho das assemblies .NET Framework é:

```text
C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21\net48\
```

Portanto revise TODO caminho antigo relacionado ao Openness.

---

# 4. MIGRAÇÃO DAS ASSEMBLIES SIEMENS

Esta é uma das partes mais importantes.

No V20 era comum referenciar:

```text
Siemens.Engineering.dll
```

No TIA Portal V21 essa assembly monolítica foi dividida em assemblies modulares.

NÃO simplesmente troque:

```text
Siemens.Engineering.dll
```

por:

```text
Siemens.Engineering.Base.dll
```

sem verificar quais recursos o código utiliza.

Analise os namespaces e tipos utilizados em cada projeto e adicione somente as assemblies V21 realmente necessárias.

Considere, entre outras:

```text
Siemens.Engineering.Base.dll
Siemens.Engineering.Step7.dll
Siemens.Engineering.Safety.dll
Siemens.Engineering.SafetyValidation.dll
Siemens.Engineering.WinCC.dll
Siemens.Engineering.WinCC.Extension.dll
Siemens.Engineering.WinCCUnified.dll
Siemens.Engineering.Startdrive.dll
Siemens.Engineering.Dcc.dll
Siemens.Engineering.Sinumerik.dll
Siemens.Engineering.Sivarc.dll
Siemens.Engineering.Testsuite.dll
Siemens.Engineering.ScadaExporter.dll
Siemens.Engineering.CFC.dll
Siemens.Engineering.SafeKinematics.dll
```

Escolha as DLLs com base no código REAL existente.

Exemplos:

### Recursos básicos do Openness

Adicionar:

```text
Siemens.Engineering.Base.dll
```

### STEP 7 / PLC

Provavelmente:

```text
Siemens.Engineering.Base.dll
Siemens.Engineering.Step7.dll
```

### WinCC Unified

Utilizar conforme necessário:

```text
Siemens.Engineering.Base.dll
Siemens.Engineering.WinCCUnified.dll
```

Não adicionar `WinCC.Extension` apenas por precaução se o projeto trabalha exclusivamente com Unified e não utiliza funcionalidades que exijam essa assembly.

### WinCC Basic / Comfort / Advanced

Avaliar:

```text
Siemens.Engineering.Base.dll
Siemens.Engineering.WinCC.dll
Siemens.Engineering.WinCC.Extension.dll
```

### Startdrive

Avaliar:

```text
Siemens.Engineering.Base.dll
Siemens.Engineering.Step7.dll
Siemens.Engineering.Startdrive.dll
```

Não adicione DLLs Siemens sem necessidade.

O objetivo é ter dependências mínimas e corretas.

---

# 5. MIGRAR TODOS OS `.CSPROJ`

Analise todos os arquivos `.csproj`.

Remova referências antigas incompatíveis com V21.

Exemplo de referência antiga:

```xml
<Reference Include="Siemens.Engineering">
    <HintPath>C:\Program Files\Siemens\Automation\Portal V20\PublicAPI\V20\Siemens.Engineering.dll</HintPath>
</Reference>
```

Migre para as assemblies V21 necessárias.

Exemplo conceitual:

```xml
<Reference Include="Siemens.Engineering.Base">
    <HintPath>C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21\net48\Siemens.Engineering.Base.dll</HintPath>
    <Private>False</Private>
</Reference>
```

e, quando necessário:

```xml
<Reference Include="Siemens.Engineering.Step7">
    <HintPath>C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21\net48\Siemens.Engineering.Step7.dll</HintPath>
    <Private>False</Private>
</Reference>
```

IMPORTANTE:

Para assemblies Siemens Engineering:

```text
Copy Local = False
```

No `.csproj`, isso normalmente corresponde a:

```xml
<Private>False</Private>
```

Não copie DLLs Siemens Engineering para `bin`.

Não distribua cópias locais das DLLs Siemens se não houver uma justificativa técnica muito clara.

---

# 6. .NET FRAMEWORK

TIA Portal Openness V21 deve utilizar Microsoft .NET Framework 4.8.

Verifique todos os projetos relacionados ao Openness.

Quando necessário, configure:

```xml
<TargetFrameworkVersion>v4.8</TargetFrameworkVersion>
```

ou equivalente conforme o formato do projeto.

Não converta arbitrariamente um projeto .NET Framework clássico para .NET moderno.

O objetivo desta tarefa NÃO é modernizar toda a aplicação.

O objetivo é compatibilidade estável com:

```text
.NET Framework 4.8
TIA Portal Openness V21
```

---

# 7. ASSEMBLY RESOLVER

Procure código semelhante a:

```csharp
AppDomain.CurrentDomain.AssemblyResolve
```

ou métodos como:

```csharp
MyResolver
ResolveAssembly
LoadSiemensAssembly
GetTiaPortalPath
FindOpenness
```

Se existir lógica que aponta para:

```text
Portal V20\PublicAPI\V20\
```

migração obrigatória para a estrutura V21:

```text
Portal V21\PublicAPI\V21\net48\
```

Porém, prefira uma solução robusta.

Se a arquitetura atual permitir, evite espalhar caminhos hardcoded pelo projeto.

Centralize a resolução do TIA Portal em uma única classe/configuração.

---

# 8. REGISTRY DO OPENNESS

Procure referências como:

```text
HKEY_LOCAL_MACHINE\SOFTWARE\Siemens\Automation\Openness\20.0
```

ou equivalentes.

No V21, considere a nova estrutura correspondente a:

```text
HKEY_LOCAL_MACHINE\SOFTWARE\Siemens\Automation\Openness\21.0\PublicAPI\21.0.0.0\net48
```

Adapte código de descoberta da instalação quando necessário.

Se a aplicação usa o Registry para descobrir automaticamente a instalação Siemens, preserve esse comportamento em vez de simplesmente hardcodar `C:\Program Files`.

A solução ideal deve funcionar mesmo se o TIA Portal estiver instalado em um diretório diferente do padrão.

---

# 9. OPENNESS FIREWALL / ALLOWLIST

Procure lógica relacionada a:

```text
Whitelist
Openness\20.0\Whitelist
```

No V21 houve mudança para a AllowList version-independent.

Avalie qualquer código relacionado a isso e migre quando aplicável.

Não altere configurações de segurança arbitrariamente.

Não implemente bypass inseguro.

Apenas adapte código/configuração existente para o mecanismo suportado pelo V21.

---

# 10. PUBLIC KEY TOKENS E CONFIGURAÇÕES DE ASSEMBLY

Procure em:

```text
app.config
*.config
*.csproj
scripts
assembly binding
reflection loaders
```

por public key tokens, strong names ou referências fixas às assemblies antigas Siemens.

Se houver dependência explícita dos tokens usados pelo V20, atualize de acordo com as assemblies reais do V21.

Não altere tokens de bibliotecas que não sejam Siemens/TIA relacionadas.

---

# 11. APP.CONFIG

Inspecione todos os `app.config`.

Procure:

- `probing`;
- `assemblyBinding`;
- `dependentAssembly`;
- `codeBase`;
- caminhos V20;
- Siemens.Engineering;
- versão 20;
- PublicAPI;
- loaders customizados.

Migre somente o necessário para V21.

Se existirem regras antigas destinadas exclusivamente a carregar `Siemens.Engineering.dll`, reavalie-as considerando a arquitetura modular do V21.

---

# 12. ALTERAÇÕES DE API ENTRE V20 E V21

Depois de corrigir referências, compile o projeto.

Utilize os erros de compilação para identificar APIs V20 que mudaram no V21.

Não faça alterações especulativas.

Para cada erro Siemens.Engineering:

1. identificar o namespace/tipo antigo;
2. identificar em qual assembly ou namespace V21 ele passou a existir;
3. adaptar o código;
4. recompilar;
5. repetir até eliminar os erros.

Tenha atenção especial a:

- interfaces que mudaram de namespace;
- recursos que passaram a utilizar `GetService<T>()`;
- APIs de WinCC;
- WinCC Unified;
- STEP 7;
- tecnologia/motion;
- Startdrive;
- comparação;
- ProjectBase;
- Add-Ins;
- Feedback API;
- Progress API;
- MessageBox API.

Não altere a lógica funcional da aplicação além do necessário para compatibilidade V21.

---

# 13. ADD-INS

Se este repositório possuir TIA Portal Add-Ins, trate-os separadamente.

No V21 a arquitetura das assemblies de Add-In também mudou.

Procure:

```text
Siemens.Engineering.AddIn.dll
PublicAPI\V20.AddIn
```

Não preserve referências V20 incompatíveis.

Avalie as novas assemblies, por exemplo:

```text
Siemens.Engineering.AddIn.Base.dll
Siemens.Engineering.AddIn.Step7.dll
Siemens.Engineering.AddIn.Safety.dll
Siemens.Engineering.AddIn.Permissions.dll
Siemens.Engineering.AddIn.Utilities.dll
```

e as assemblies gerais correspondentes, como:

```text
Siemens.Engineering.Base.dll
Siemens.Engineering.Step7.dll
```

Adicione apenas o necessário.

---

# 14. PROJETOS TIA `.AP20` E `.ZAP20`

Se encontrar arquivos:

```text
*.ap20
*.zap20
```

NÃO:

- edite binariamente;
- faça replace interno;
- mude apenas a extensão para `.ap21` ou `.zap21`;
- tente modificar o conteúdo com editor de texto.

Esses arquivos precisam ser migrados pelo mecanismo suportado pelo TIA Portal V21.

Se houver automação segura disponível nesta máquina para abrir/migrar o projeto através do TIA Portal V21, utilize-a somente se não houver risco para o original.

Sempre preserve o arquivo original.

Caso a migração automática do projeto TIA não possa ser realizada seguramente, não invente uma conversão.

Marque explicitamente no relatório:

```text
AÇÃO MANUAL NECESSÁRIA: migrar projeto TIA V20 no TIA Portal V21.
```

O código do repositório, entretanto, deve continuar sendo migrado normalmente.

---

# 15. SCRIPTS

Inspecione todos os scripts.

Exemplos:

```text
*.ps1
*.bat
*.cmd
*.py
*.sh
```

Atualize:

- caminhos V20;
- executáveis do Portal V20;
- PublicAPI V20;
- DLLs Siemens antigas;
- variáveis contendo V20;
- Registry V20;
- argumentos de versão;
- nomes de projeto.

Não troque números `20` que não representem a versão do TIA Portal.

---

# 16. PYTHON / MCP / BRIDGES

Se este repositório possuir:

- servidor MCP;
- bridge Python ↔ C#;
- CLI;
- subprocess;
- JSON-RPC;
- scripts que iniciam executáveis C#;
- wrappers para Openness;

verifique toda a cadeia.

Uma aplicação pode compilar corretamente e ainda falhar porque um script externo continua esperando algo como:

```text
V20
Portal V20
Siemens.Engineering.dll
PublicAPI\V20
```

Migre a integração completa, não apenas o `.csproj`.

---

# 17. CONFIGURAÇÕES DO CODEX / IA

Procure também em:

```text
AGENTS.md
CLAUDE.md
README.md
docs/
prompts/
.codex/
.vscode/
mcp.json
settings.json
config.json
*.toml
```

por instruções mencionando V20.

Atualize para V21 quando estiverem descrevendo o ambiente atual.

Não altere documentação histórica cuja finalidade seja explicitamente registrar comportamento antigo.

---

# 18. DOCUMENTAÇÃO

Atualize documentação operacional para indicar que o projeto utiliza:

```text
TIA Portal V21
TIA Portal Openness V21
.NET Framework 4.8
```

Atualize:

- README;
- instalação;
- requisitos;
- troubleshooting;
- exemplos de caminhos;
- comandos;
- screenshots referenciados por versão, quando aplicável;
- instruções para colaboradores.

Não diga apenas “V21” se as instruções continuarem tecnicamente descrevendo V20.

---

# 19. CENTRALIZAÇÃO DE VERSÃO

Se atualmente existem dezenas de strings hardcoded como:

```text
V20
20.0
20.0.0.0
Portal V20
PublicAPI\V20
```

espalhadas pelo código, avalie cuidadosamente uma pequena refatoração para centralizar essas informações.

Exemplo conceitual:

```csharp
internal static class TiaPortalVersion
{
    public const string VersionName = "V21";
    public const string MajorVersion = "21";
    public const string RegistryVersion = "21.0";
    public const string ApiVersion = "21.0.0.0";
}
```

ou configuração equivalente.

Só faça isso se melhorar claramente a manutenção sem introduzir complexidade desnecessária.

Minha preferência é evitar que uma futura migração V21 → V22 exija novamente alterar dezenas de arquivos.

---

# 20. NÃO QUEBRE O COMPORTAMENTO EXISTENTE

Preserve:

- arquitetura atual;
- protocolo MCP existente;
- nomes das ferramentas expostas à IA;
- comportamento funcional;
- APIs públicas do projeto;
- parâmetros de CLI;
- estrutura de respostas;
- bibliotecas internas;
- regras de automação;
- funcionalidades já existentes.

A migração deve ser a menor alteração segura necessária para V21.

Não aproveite para fazer refatorações cosméticas gigantes.

---

# 21. COMPILAÇÃO

Após as mudanças, localize a solução principal e compile.

Tente, conforme o ambiente disponível:

```powershell
dotnet build
```

ou:

```powershell
msbuild
```

ou o mecanismo correto para o tipo de projeto.

Como se trata de .NET Framework 4.8 e DLLs do TIA Portal, escolha o mecanismo compatível com a solução existente.

Não considere a migração terminada enquanto houver erros de compilação que possam ser corrigidos.

Para cada erro:

1. leia o erro;
2. identifique a causa;
3. corrija;
4. recompile.

---

# 22. VERIFICAR SE O TIA PORTAL V21 ESTÁ INSTALADO

Verifique, sem modificar o sistema, se existe:

```text
C:\Program Files\Siemens\Automation\Portal V21\
```

e especialmente:

```text
C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21\net48\
```

Liste as DLLs disponíveis nesse diretório.

Use as DLLs REALMENTE instaladas como referência para validar os nomes.

Não invente DLLs ou caminhos.

Se o TIA Portal V21 estiver instalado em outro local, descubra pelo Registry/configuração disponível.

---

# 23. VALIDAÇÃO DAS DLLS

Confirme que todas as DLLs referenciadas no `.csproj` realmente existem.

Por exemplo:

```text
Siemens.Engineering.Base.dll
Siemens.Engineering.Step7.dll
```

e demais módulos utilizados.

Se uma DLL não existir:

- não invente o caminho;
- descubra se o componente Siemens correspondente não está instalado;
- reporte claramente.

---

# 24. TESTE DE EXECUÇÃO

Se o ambiente permitir executar a aplicação sem risco:

1. faça build;
2. execute a aplicação;
3. verifique carregamento das assemblies;
4. verifique se não ocorre `FileNotFoundException`;
5. verifique se não ocorre `FileLoadException`;
6. verifique se não ocorre `TypeLoadException`;
7. verifique se não ocorre `MissingMethodException`;
8. verifique se o processo identifica TIA Portal V21;
9. verifique se consegue encontrar/abrir ou conectar à instância correta quando esse comportamento fizer parte da aplicação.

Não abra nem modifique projetos industriais reais sem necessidade.

Priorize testes não destrutivos.

---

# 25. VARREDURA FINAL OBRIGATÓRIA

Quando considerar a migração terminada, faça NOVAMENTE uma busca global por:

```text
V20
v20
Portal V20
20.0
20.0.0.0
PublicAPI\V20
V20.AddIn
Siemens.Engineering.dll
Siemens.Engineering.Hmi.dll
Siemens.Engineering.AddIn.dll
Openness\20.0
.ap20
.zap20
```

Classifique cada ocorrência restante como:

```text
1. ERRO — ainda precisa migrar
2. LEGÍTIMA — referência histórica/documentação
3. ARQUIVO TIA V20 aguardando conversão
4. CONTEÚDO gerado/cache que não deve ser editado
```

Não finalize enquanto houver uma ocorrência classe `ERRO`.

---

# 26. VERIFICAR GIT DIFF

Antes de concluir:

```bash
git diff
git status
```

Revise as alterações.

Procure por:

- substituições erradas;
- números alterados por engano;
- arquivos não relacionados;
- formatação massivamente alterada;
- arquivos binários modificados;
- segredos;
- credenciais;
- configurações pessoais.

Reverta alterações acidentais sem apagar alterações pré-existentes do usuário.

---

# 27. CRITÉRIO DE ACEITAÇÃO

Considere a tarefa concluída somente quando:

- não existirem dependências operacionais indevidas do Openness V20;
- os `.csproj` apontarem para as assemblies corretas do V21;
- as referências antigas a `Siemens.Engineering.dll` tiverem sido migradas para os módulos V21 necessários;
- o target pertinente estiver em .NET Framework 4.8;
- caminhos de PublicAPI apontarem corretamente para `V21\net48`;
- AssemblyResolve/configuração estiverem compatíveis;
- Registry estiver compatível quando utilizado;
- Add-Ins estiverem migrados, se existirem;
- scripts estiverem atualizados;
- MCP/bridges estiverem atualizados;
- documentação operacional estiver atualizada;
- solução compilar, sempre que o ambiente possuir as dependências necessárias;
- erros de API V20→V21 tiverem sido corrigidos;
- uma busca global final não revelar referências V20 operacionais esquecidas.

---

# 28. NÃO FAÇA

Não:

- faça substituição global cega;
- renomeie `.ap20` para `.ap21`;
- modifique binários Siemens;
- copie DLLs do TIA Portal para o repositório;
- configure `Copy Local = True` para Siemens.Engineering;
- altere funcionalidades não relacionadas;
- faça grandes refatorações cosméticas;
- remova código porque não entendeu;
- esconda erros de compilação;
- comente código problemático apenas para conseguir compilar;
- use mocks para fingir que a migração funciona;
- ignore warnings diretamente relacionados ao Openness;
- invente APIs V21;
- invente namespaces;
- invente caminhos;
- assuma que uma DLL existe sem verificar;
- destrua arquivos V20 originais.

---

# 29. AUTONOMIA

Você tem autorização para editar todos os arquivos de texto/código/configuração deste repositório que precisem ser alterados para concluir a migração.

NÃO pare depois da análise.

NÃO entregue apenas uma lista do que eu deveria fazer.

FAÇA as modificações.

Quando encontrar problemas, investigue e resolva você mesmo sempre que tecnicamente possível.

Não peça confirmação para alterações normais necessárias à migração.

Somente preserve e reporte algo quando não puder ser modificado de forma segura, como um projeto binário `.ap20` que exija migração pelo próprio TIA Portal.

---

# 30. RELATÓRIO FINAL

Ao terminar, apresente um relatório no seguinte formato:

## MIGRAÇÃO TIA PORTAL V20 → V21

### Status

```text
SUCESSO
SUCESSO COM PENDÊNCIAS
FALHA
```

### Arquivos analisados

Número total aproximado.

### Arquivos modificados

Liste cada arquivo relevante.

### Referências V20 encontradas

Liste os principais tipos de ocorrência.

### Alterações realizadas

Agrupe por:

```text
Openness
Assemblies
.NET Framework
Registry
Assembly Resolver
C#
Python
MCP
Scripts
Configurações
Documentação
Add-Ins
Projetos TIA
```

### Assemblies V21 utilizadas

Liste exatamente as DLLs adicionadas.

### Assemblies removidas

Liste as referências V20 removidas.

### Build

Informe:

```text
comando executado
resultado
warnings
errors
```

### Testes realizados

Liste os testes.

### Referências V20 restantes

Liste TODAS e explique por que continuam existindo.

### Pendências manuais

Liste somente o que realmente não pôde ser resolvido automaticamente.

### Riscos / observações

Liste qualquer mudança de API V21 que mereça revisão.

---

# 31. META ADICIONAL: FACILITAR FUTURAS VERSÕES

Durante a migração, observe onde a versão do TIA Portal está excessivamente hardcoded.

Quando puder ser feito com alteração pequena e segura, centralize:

```text
versão
caminho
Registry
PublicAPI
```

para que uma futura atualização para V22 não exija uma nova substituição massiva.

Não transforme isso em uma grande refatoração.

---

# INÍCIO DA EXECUÇÃO

Comece agora.

A ordem obrigatória é:

```text
1. Mapear o repositório
2. Encontrar todas as dependências V20
3. Identificar a arquitetura do Openness utilizada
4. Verificar instalação local do TIA Portal V21
5. Identificar assemblies V21 realmente necessárias
6. Migrar csproj/configurações
7. Migrar código
8. Migrar AssemblyResolve/Registry
9. Migrar scripts/MCP
10. Atualizar documentação
11. Compilar
12. Corrigir erros
13. Testar
14. Fazer varredura global por V20
15. Revisar git diff
16. Entregar relatório final
```

Faça a migração completa e não apenas uma análise.