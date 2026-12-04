@echo off
REM Internationalization gate for the C# surfaces (ENDPOINT_SYNC_PLAN.md task P4.2, docs/I18N.md "Checks"). Options
REM are documented at the top of check-i18n.cs; extra arguments (--ratchet, --list FILE) pass through.
REM Needs the .NET 10 SDK. Exit code 0 means no problems.
dotnet run --file "%~dp0check-i18n.cs" -- --root "%~dp0.." %*
exit /b %ERRORLEVEL%
