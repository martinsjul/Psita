# Recebe a ação e os caminhos opcionais das ferramentas.
param(
    [ValidateSet('Build', 'Run', 'Editor', 'Test', 'Capture')]
    [string]$Action = 'Build',
    [string]$GodotPath,
    [string]$DotnetPath
)

# Auxiliar de desenvolvimento; o jogo e os testes são C#.
$ErrorActionPreference = 'Stop'
$taskProjectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskWork = Join-Path $taskProjectRoot '.work'
# Procura o SDK local ou usa o executável disponível no PATH.
$taskLocalSdk = Join-Path $taskWork 'dotnet\dotnet.exe'
if (-not $DotnetPath) {
    $DotnetPath = if (Test-Path -LiteralPath $taskLocalSdk) { $taskLocalSdk } else { (Get-Command dotnet -ErrorAction Stop).Source }
}
if (-not (Test-Path -LiteralPath $DotnetPath)) { throw "SDK não encontrado: $DotnetPath" }
# Localiza o Godot pelo JSON, pela variável de ambiente ou pelo PATH.
$taskDevConfig = Join-Path $taskWork 'development.json'
if (-not $GodotPath -and (Test-Path -LiteralPath $taskDevConfig)) {
    $GodotPath = (Get-Content -LiteralPath $taskDevConfig -Raw | ConvertFrom-Json).godot
}
if (-not $GodotPath -and $env:GODOT4) { $GodotPath = $env:GODOT4 }
if (-not $GodotPath) {
    $taskGodotCommand = Get-Command godot, godot4 -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($taskGodotCommand) { $GodotPath = $taskGodotCommand.Source }
}
# Guarda o ambiente atual para restaurá-lo quando o auxiliar terminar.
$taskEnvironmentNames = @('DOTNET_ROOT','DOTNET_CLI_HOME','NUGET_PACKAGES','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_GENERATE_ASPNET_CERTIFICATE','DOTNET_ADD_GLOBAL_TOOLS_TO_PATH','CALOPSET_SAVE_PATH','PATH')
$taskPreviousEnvironment = @{}
foreach ($taskName in $taskEnvironmentNames) { $taskPreviousEnvironment[$taskName] = [Environment]::GetEnvironmentVariable($taskName, 'Process') }
$taskLocation = Get-Location
try {
    Set-Location -LiteralPath $taskProjectRoot
    # Usa o SDK e os caches do projeto durante esta execução.
    $env:DOTNET_ROOT = Split-Path -Parent $DotnetPath
    $env:DOTNET_CLI_HOME = Join-Path $taskWork 'dotnet-home'
    $env:NUGET_PACKAGES = Join-Path $taskWork 'nuget-packages'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    $env:PATH = $env:DOTNET_ROOT + ';' + $env:PATH
    # Reaproveita os pacotes que acompanham a instalação do Godot.
    $taskLocalFeed = Join-Path $taskWork 'nuget'
    New-Item -ItemType Directory -Path $taskLocalFeed -Force | Out-Null
    if ($GodotPath) {
        $taskGodotFeed = Join-Path (Split-Path -Parent $GodotPath) 'GodotSharp\Tools\nupkgs'
        if (Test-Path -LiteralPath $taskGodotFeed) {
            Get-ChildItem -LiteralPath $taskGodotFeed -Filter '*.nupkg' | Copy-Item -Destination $taskLocalFeed -Force
        }
    }
    # Só abre o Godot se a compilação for concluída.
    & $DotnetPath build Calopset.csproj --nologo --ignore-failed-sources --disable-build-servers
    if ($LASTEXITCODE -ne 0) { throw 'A compilação C# falhou.' }
    if ($Action -eq 'Build') { return }
    if ($Action -in @('Test', 'Capture')) {
        # Impede que as verificações carreguem o progresso do jogador.
        $env:CALOPSET_SAVE_PATH = Join-Path $taskWork 'test-bootstrap.json'
    }
    if (-not $GodotPath -or -not (Test-Path -LiteralPath $GodotPath)) {
        throw 'Informe o Godot com suporte a .NET usando -GodotPath ou a variável GODOT4.'
    }
    # Executa o modo escolhido e repassa falhas dos testes.
    switch ($Action) {
        'Editor' { & $GodotPath --path $taskProjectRoot --editor }
        'Run' { & $GodotPath --path $taskProjectRoot }
        'Test' {
            & $GodotPath --headless --path $taskProjectRoot res://tests/TestRunner.tscn -- --suite=all
            if ($LASTEXITCODE -ne 0) { throw 'Os testes C# falharam.' }
        }
        'Capture' {
            & $GodotPath --audio-driver Dummy --path $taskProjectRoot res://tests/TestRunner.tscn -- --suite=ui
            if ($LASTEXITCODE -ne 0) { throw 'A verificação visual C# falhou.' }
        }
    }
} finally {
    # Devolve a pasta e as variáveis ao estado anterior.
    Set-Location -LiteralPath $taskLocation
    foreach ($taskName in $taskEnvironmentNames) {
        [Environment]::SetEnvironmentVariable($taskName, $taskPreviousEnvironment[$taskName], 'Process')
    }
}
