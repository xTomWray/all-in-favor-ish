@echo off
rem Double-click this file to open the app on a virtual phone. docs\play.md says what you can try.
title All in Favor-ish
rem pushd gives a network folder a drive letter for a moment, because programs cannot start in \\server\folder.
pushd "%~dp0.."
powershell -NoProfile -ExecutionPolicy Bypass -File build\play.ps1 %*
set result=%errorlevel%
popd
if not "%result%"=="0" pause
exit /b %result%
