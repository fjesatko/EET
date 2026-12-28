@echo off
echo ========================================================
echo  Kompilace EET 2.0 Clientu do samostatneho EetClient.exe
echo ========================================================

dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true -o ./publish/win-x64

if %ERRORLEVEL% EQU 0 (
    echo.
    echo [OK] Uspesne zkompilovano!
    echo Vysledny soubor: ./publish/win-x64/EetClient.exe
    copy /Y ".\publish\win-x64\EetClient.exe" ".\EetClient.exe"
    echo Zkopirovano do aktualni slozky: EetClient.exe
) else (
    echo.
    echo [CHYBA] Kompilace selhala. Ujistete se, ze mate nainstalovane .NET SDK 8 nebo novejsi.
)
pause
