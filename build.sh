#!/bin/bash
echo "========================================================"
echo " Kompilace EET 2.0 Clientu do samostatného spustitelného souboru"
echo "========================================================"

# Kompilace pro Windows x64
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true -o ./publish/win-x64
if [ $? -eq 0 ]; then
    echo "✅ Windows build: ./publish/win-x64/EetClient.exe"
    cp ./publish/win-x64/EetClient.exe ./EetClient.exe 2>/dev/null || true
fi

# Volitelný lokální build pro testování
dotnet build -c Release
