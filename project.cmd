@echo off
rem Mantem as variaveis deste launcher apenas nesta execucao.
setlocal DisableDelayedExpansion
rem Localiza o projeto pela pasta deste arquivo.
set "CALOPSET_ROOT=%~dp0"
rem Prioriza o SDK local e depois procura dotnet no PATH.
set "CALOPSET_DOTNET="
if exist "%CALOPSET_ROOT%.work\dotnet\dotnet.exe" set "CALOPSET_DOTNET=%CALOPSET_ROOT%.work\dotnet\dotnet.exe"
if not defined CALOPSET_DOTNET for /f "delims=" %%D in ('where dotnet.exe 2^>nul') do if not defined CALOPSET_DOTNET set "CALOPSET_DOTNET=%%D"
if not defined CALOPSET_DOTNET (
    echo SDK .NET 10 nao encontrado. Consulte o README do projeto.
    exit /b 1
)
rem Configura o SDK e os caches sem mudar o ambiente permanente.
for %%D in ("%CALOPSET_DOTNET%") do set "DOTNET_ROOT=%%~dpD"
set "DOTNET_CLI_HOME=%CALOPSET_ROOT%.work\dotnet-home"
set "NUGET_PACKAGES=%CALOPSET_ROOT%.work\nuget-packages"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_GENERATE_ASPNET_CERTIFICATE=false"
set "DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false"
set "MSBUILDDISABLENODEREUSE=1"
set "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true"
set "PATH=%DOTNET_ROOT%;%PATH%"
rem Garante que a pasta de pacotes locais existe.
if not exist "%CALOPSET_ROOT%.work\nuget" mkdir "%CALOPSET_ROOT%.work\nuget"
rem Executa o launcher C# a partir da raiz e repassa os argumentos.
pushd "%CALOPSET_ROOT%" || exit /b 1
"%CALOPSET_DOTNET%" run --project "%CALOPSET_ROOT%tools\Launcher\Launcher.csproj" --no-launch-profile -- %*
rem Restaura a pasta anterior e devolve o resultado ao CMD.
set "CALOPSET_EXIT=%ERRORLEVEL%"
popd
exit /b %CALOPSET_EXIT%
