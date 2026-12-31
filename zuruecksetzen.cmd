@echo off
rem notfall: skin weg, taskleiste und altes hintergrundbild wieder her
taskkill /im zack.exe /f >nul 2>&1
ping -n 2 127.0.0.1 >nul
start "" /wait "%~dp0zack.exe" --restore
