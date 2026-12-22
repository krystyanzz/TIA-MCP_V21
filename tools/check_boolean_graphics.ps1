# Offline structural checks. No TIA session or project is required.
param([string]$Server = "$PSScriptRoot/../src/TiaMcpServer/bin/Release/net48/TiaMcpServer.exe")
$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path $Server).Path)
$portal = $assembly.GetType('TiaMcpServer.Siemens.Portal', $true)
$render = $portal.GetMethod('MakeGraphicalFc', [Reflection.BindingFlags]'NonPublic,Static')

function Confirm-BooleanNetwork([string]$Language, [string[]]$Conditions, [string]$Parts, [string]$Inversions) {
    [string[][]]$groups = @($Conditions | ForEach-Object { ,$_.Split('|') })
    [string[]]$terms = @($groups | ForEach-Object { $_ })
    [string[]]$inputs = @($terms | ForEach-Object { $_.TrimStart('!') })
    [xml]$doc = $render.Invoke($null, @('TestLogic', $terms, $inputs, 42, $Language, $groups))
    $languages = $doc.SelectNodes('//ProgrammingLanguage') | ForEach-Object { $_.InnerText }
    if (($languages -join ',') -ne "$Language,$Language") { throw 'Language mismatch' }
    $nodes = $doc.SelectNodes('//*[local-name()="Part"]')
    if (($nodes.Name -join ',') -ne $Parts) { throw 'Unexpected parts' }
    $pins = $doc.SelectNodes('//*[local-name()="Negated"]') | ForEach-Object { $_.GetAttribute('Name') }
    if (($pins -join ',') -ne $Inversions) { throw 'Negated input mismatch' }
    $ids = @{}
    foreach ($node in $doc.SelectNodes('//*[local-name()="Part" or local-name()="Access" or local-name()="Wire"]')) {
        $ids.Add($node.UId, $node.LocalName)
    }
    foreach ($pin in $doc.SelectNodes('//*[local-name()="NameCon" or local-name()="IdentCon"]')) {
        $expected = if ($pin.LocalName -eq 'NameCon') { 'Part' } else { 'Access' }
        if ($ids[$pin.UId] -ne $expected) { throw 'Broken connection' }
    }
    Write-Output "$Language $Parts OK"
}

Confirm-BooleanNetwork FBD @('Auto|Manual','!Fault') 'O,A,Coil' 'in2'
Confirm-BooleanNetwork FBD @('!Low|High') 'O,Coil' 'in1'
Confirm-BooleanNetwork FBD @('Ready','!Fault') 'A,Coil' 'in2'
Confirm-BooleanNetwork LAD @('Ready','!Fault') 'Contact,Contact,Coil' 'operand'
