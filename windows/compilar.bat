@echo off
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (echo Compilador do .NET Framework 4 nao encontrado. & pause & exit /b 1)
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:Netscope.exe /win32icon:Netscope.ico /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /resource:..\data\oui.txt,oui.txt *.cs
if errorlevel 1 (echo. & echo Deu erro. Envie um print desta janela. & pause & exit /b 1)
echo Pronto! Abra o Netscope.exe
pause
