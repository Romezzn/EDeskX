@echo off
rem Cierra EDeskX antes de compilar.
dotnet build "%~dp0src\EDeskX.csproj" -c Release -o "%~dp0app"
