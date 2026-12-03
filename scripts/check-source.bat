@echo off
REM Source guardrails: file size budget, em-dashes, and localhost (ENDPOINT_SYNC_PLAN.md task P0.5). The rules and
REM options are documented at the top of check-source.cs; extra arguments (--ratchet, --quiet) pass through.
REM Needs the .NET 10 SDK. Exit code 0 means no violations.
dotnet run --file "%~dp0check-source.cs" -- --root "%~dp0.." %*
exit /b %ERRORLEVEL%
