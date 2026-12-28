// ============================================================================
// Modul: EET2Module
// Určeno pro: Xojo 2020+ (Desktop, Console, Web)
// Účel: Odesílání účtenek do systému EET 2.0 (v4) na Windows pomocí EetClient.exe
// Copyright (c) Trutech 2026. Všechna práva vyhrazena.
// ============================================================================

Module EET2Module

  // ── Datová struktura pro tržbu ─────────────────────────────────────────────
  Class EETTrzba
    Public Property EicPopl As String           // DIČ poplatníka např. "CZ00000019"
    Public Property IdJednotky As Integer       // ID provozovny/jednotky (1 - 999999999)
    Public Property IdPokl As String           // Označení pokladního zařízení např. "POKL-01"
    Public Property PoradCis As String         // Pořadové číslo účtenky např. "2026/0001"
    Public Property CelkTrzba As Double        // Celková částka tržby např. 1250.50
    Public Property PrvniZaslani As Boolean = True // True při běžném odeslání, False při opakovaném
    Public Property Overeni As Boolean = False     // True pro zkušební ověření bez zápisu
    Public Property EicPoverujiciho As String = "" // Volitelné EIC pověřujícího poplatníka
    Public Property UrcenoCerpZuct As Double = 0.0 // Volitelně částka určená k čerpání
    Public Property CerpZuct As Double = 0.0      // Volitelně čerpaná částka
  End Class

  // ── Datová struktura pro výsledek ──────────────────────────────────────────
  Class EETResult
    Public Property Success As Boolean         // True = tržba byla úspěšně zaevidována
    Public Property Pok As String             // Potvrzovací kód pokladny (POK)
    Public Property UuidZpravy As String      // UUID odeslané datové zprávy
    Public Property DatPrij As String         // Čas přijetí zprávy na serveru FS
    Public Property IsTest As Boolean         // True pokud odpověděl testovací Playground
    Public Property ErrorCode As String       // Kód chyby (např. -1 až 999)
    Public Property ErrorMessage As String    // Textový popis chyby
  End Class

  // ── Hlavní odesílací metoda ────────────────────────────────────────────────
  Public Function OdeslatTrzbu(trzba As EETTrzba, certFilePath As String, certPassword As String, isPlayground As Boolean = True, exeFilePath As String = "") As EETResult
    Var result As New EETResult
    result.Success = False

    // 1. Validace vstupů
    If trzba = Nil Then
      result.ErrorMessage = "Chyba: Objekt tržby je Nil."
      Return result
    End If

    If certFilePath.Trim = "" Or Not FolderItem.IsAbsolutePath(certFilePath) Then
      // Pokud nebyla zadána absolutní cesta, hledat vedle aplikace
      Var certFile As FolderItem = SpecialFolder.CurrentWorkingDirectory.Child(certFilePath)
      If certFile.Exists Then
        certFilePath = certFile.NativePath
      End If
    End If

    // 2. Nalezení spustitelného souboru EetClient.exe
    If exeFilePath.Trim = "" Then
      Var exeFile As FolderItem = SpecialFolder.CurrentWorkingDirectory.Child("EetClient.exe")
      If Not exeFile.Exists Then
        exeFile = SpecialFolder.ApplicationData.Child("EetClient.exe")
      End If
      If exeFile.Exists Then
        exeFilePath = exeFile.NativePath
      Else
        exeFilePath = "EetClient.exe"
      End If
    End If

    // 3. Sestavení JSON požadavku
    Var json As New JSONItem
    json.Value("eic_popl") = trzba.EicPopl
    json.Value("id_jednotky") = trzba.IdJednotky
    json.Value("id_pokl") = trzba.IdPokl
    json.Value("porad_cis") = trzba.PoradCis
    json.Value("celk_trzba") = Format(trzba.CelkTrzba, "-0.00")
    json.Value("prvni_zaslani") = trzba.PrvniZaslani
    json.Value("overeni") = trzba.Overeni

    If trzba.EicPoverujiciho.Trim <> "" Then
      json.Value("eic_poverujiciho") = trzba.EicPoverujiciho.Trim
    End If
    If trzba.UrcenoCerpZuct <> 0.0 Then
      json.Value("urceno_cerp_zuct") = Format(trzba.UrcenoCerpZuct, "-0.00")
    End If
    If trzba.CerpZuct <> 0.0 Then
      json.Value("cerp_zuct") = Format(trzba.CerpZuct, "-0.00")
    End If

    // 4. Uložení JSON do dočasného souboru (eliminuje problémy s escapováním uvozovek v Shellu)
    Var tempFolder As FolderItem = SpecialFolder.Temporary
    Var tempJsonFile As FolderItem = tempFolder.Child("eet_req_" + Microseconds.ToString + ".json")
    
    Try
      Var tos As TextOutputStream = TextOutputStream.Create(tempJsonFile)
      tos.Write(json.ToString)
      tos.Close
    Catch e As IOException
      result.ErrorMessage = "Chyba při vytváření dočasného souboru JSON: " + e.Message
      Return result
    End Try

    // 5. Spuštění EetClient.exe přes Shell
    Var s As New Shell
    s.Mode = 0 // Synchronní režim

    Var modeParam As String = If(isPlayground, "--pg", "--prod")
    Var cmdLine As String = """" + exeFilePath + """ --cert """ + certFilePath + """ --pass """ + certPassword + """ --file """ + tempJsonFile.NativePath + """ " + modeParam

    #If TargetWindows Then
      s.Execute(cmdLine)
    #Else
      // Podpora i pro macOS/Linux pokud byl EetClient publikován pro danou platformu
      s.Execute(cmdLine)
    #EndIf

    // 6. Úklid dočasného souboru
    Try
      If tempJsonFile.Exists Then tempJsonFile.Delete
    Catch
    End Try

    // 7. Vyhodnocení výstupu
    Var outputStr As String = s.Result.Trim
    If outputStr = "" Then
      result.ErrorMessage = "EetClient.exe nevrátil žádný výstup. Chybový kód Shell: " + s.ExitCode.ToString
      Return result
    End If

    Return ParsovatVysledek(outputStr)
  End Function

  // ── Vysokorychlostní odeslání přes běžící pozadíovou službu (cca 0,1s) ─────
  Public Function OdeslatTrzbuHttp(trzba As EETTrzba, serverUrl As String = "http://127.0.0.1:8088/eet") As EETResult
    Var result As New EETResult
    result.Success = False

    If trzba = Nil Then
      result.ErrorMessage = "Chyba: Objekt tržby je Nil."
      Return result
    End If

    Var json As New JSONItem
    json.Value("eic_popl") = trzba.EicPopl
    json.Value("id_jednotky") = trzba.IdJednotky
    json.Value("id_pokl") = trzba.IdPokl
    json.Value("porad_cis") = trzba.PoradCis
    json.Value("celk_trzba") = Format(trzba.CelkTrzba, "-0.00")
    json.Value("prvni_zaslani") = trzba.PrvniZaslani
    json.Value("overeni") = trzba.Overeni
    If trzba.EicPoverujiciho.Trim <> "" Then json.Value("eic_poverujiciho") = trzba.EicPoverujiciho
    If trzba.UrcenoCerpZuct <> 0.0 Then json.Value("urceno_cerp_zuct") = Format(trzba.UrcenoCerpZuct, "-0.00")
    If trzba.CerpZuct <> 0.0 Then json.Value("cerp_zuct") = Format(trzba.CerpZuct, "-0.00")

    Var http As New URLConnection
    http.RequestHeader("Content-Type") = "application/json; charset=utf-8"

    Try
      Var outputStr As String = http.SendSync("POST", serverUrl, json.ToString, 5)
      Return ParsovatVysledek(outputStr)
    Catch ex As RuntimeException
      result.ErrorMessage = "Chyba spojení s lokální EET službou: " + ex.Message
      Return result
    End Try
  End Function

  // ── Pomocné parsování JSON odpovědi ─────────────────────────────────────────
  Private Function ParsovatVysledek(outputStr As String) As EETResult
    Var result As New EETResult
    result.Success = False

    Try
      Var respJson As New JSONItem(outputStr)
      result.Success = respJson.Lookup("success", False)
      
      If result.Success Then
        result.Pok = respJson.Lookup("pok", "")
        result.UuidZpravy = respJson.Lookup("uuid_zpravy", "")
        result.DatPrij = respJson.Lookup("dat_prij", "")
        result.IsTest = respJson.Lookup("test", False)
      Else
        result.ErrorMessage = respJson.Lookup("error", "Neznámá chyba EET")
        result.ErrorCode = respJson.Lookup("error_code", "")
      End If
    Catch ex As JSONException
      result.ErrorMessage = "Neplatný JSON z EetClient: " + outputStr
    End Try

    Return result
  End Function

End Module
