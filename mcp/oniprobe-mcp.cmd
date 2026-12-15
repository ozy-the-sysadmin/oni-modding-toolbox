@echo off
rem Starts the oniprobe MCP server (stdio) from a toolbox checkout or a cached toolbox version, for repositories whose
rem .mcp.json still names this file. With the tool installed (dotnet tool install -g oniprobe), register
rem   { "mcpServers": { "oniprobe": { "command": "oniprobe", "args": ["mcp"] } } }
rem instead. Builds the tool first if needed, quietly: anything printed on stdout before the server starts would break
rem the protocol, so build output goes to the log file instead.
setlocal
set "HERE=%~dp0"
set "LOG=%LOCALAPPDATA%\oni-modding-toolbox\mcp-build.log"
if not exist "%LOCALAPPDATA%\oni-modding-toolbox" mkdir "%LOCALAPPDATA%\oni-modding-toolbox"
dotnet build "%HERE%..\tool\OniProbe.Cli\OniProbe.Cli.csproj" -c Release -nologo -v q > "%LOG%" 2>&1
if errorlevel 1 (
  echo oniprobe MCP server: build failed, see %LOG% 1>&2
  exit /b 1
)
dotnet "%HERE%..\tool\OniProbe.Cli\bin\Release\net10.0\oniprobe.dll" mcp
