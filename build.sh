#!/bin/sh
# Build trên Linux/macOS (cần mono-mcs)
mkdir -p dist && mcs -nologo -langversion:5 -target:winexe -out:dist/Edulab.exe -win32icon:src/app.ico -res:src/ui.html,ui.html -res:src/museum.html,museum.html -res:src/stage.js,stage.js -res:src/icon.png,icon.png -res:src/i18n.txt,i18n.txt -r:System.Windows.Forms -r:System.Drawing -r:System.Web.Extensions -r:System.Core -r:System.Security src/*.cs
