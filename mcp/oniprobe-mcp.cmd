@echo off
rem Starts the harness MCP server for Claude Code (stdio). Registered in a mod repository's .mcp.json:
rem   { "mcpServers": { "oniprobe": { "command": "${LOCALAPPDATA}\\oni-modding-toolbox\\v<version>\\mcp\\oniprobe-mcp.cmd" } } }
rem Builds the server first if needed, quietly: anything printed on stdout before the server starts would break the
rem protocol, so build output goes to the log file instead.
setlocal
set "HERE=%~dp0"
set "LOG=%LOCALAPPDATA%\oni-modding-toolbox\mcp-build.log"
if not exist "%LOCALAPPDATA%\oni-modding-toolbox" mkdir "%LOCALAPPDATA%\oni-modding-toolbox"
dotnet build "%HERE%OniProbe.Mcp\OniProbe.Mcp.csproj" -c Release -nologo -v q > "%LOG%" 2>&1
if errorlevel 1 (
  echo OniProbe MCP server: build failed, see %LOG% 1>&2
  exit /b 1
)
dotnet "%HERE%OniProbe.Mcp\bin\Release\net10.0-windows\OniProbe.Mcp.dll"
