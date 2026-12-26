@echo off
rem Build tren Windows bang trinh bien dich C# co san
if not exist dist mkdir dist
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /out:dist\Edulab.exe /win32icon:src\app.ico /res:src\ui.html,ui.html /res:src\museum.html,museum.html /res:src\stage.js,stage.js /res:src\icon.png,icon.png /res:src\i18n.txt,i18n.txt /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll /r:System.Security.dll src\*.cs
