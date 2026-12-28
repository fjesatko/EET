# EET 2.0 (v4.1) – Kompletní příručka a popis všech možností použití

> **Vytvořil:** Trutech s.r.o. ([www.trutech.cz](https://www.trutech.cz))  
> **Licence:** Open-source ([MIT](LICENSE))  
> **Verze:** 2.0 (specifikace rozhraní Finanční správy ČR v4.1)

---

## 📑 Obsah příručky
1. [Přehled architektury](#-přehled-architektury)
2. [Možnost 1: Běžící služba na pozadí (Doporučeno pro pokladny – odezva ~100 ms)](#-možnost-1-běžící-služba-na-pozadí-doporučeno-pro-pokladny--odezva-100-ms)
3. [Možnost 2: Volání z Xojo přes Shell (Dávkový CLI režim)](#-možnost-2-volání-z-xojo-přes-shell-dávkový-cli-režim)
4. [Možnost 3: Samostatné použití z příkazové řádky (CLI / PowerShell / CMD)](#-možnost-3-samostatné-použití-z-příkazové-řádky-cli--powershell--cmd)
5. [Možnost 4: Zkušební ověření tržby bez zápisu (`overeni = true`)](#-možnost-4-zkušební-ověření-tržby-bez-zápisu-overeni--true)
6. [Možnost 5: Dodatečné odeslání z offline fronty (`prvni_zaslani = false`)](#-možnost-5-dodatečné-odeslání-z-offline-fronty-prvni_zaslani--false)
7. [Možnost 6: Pověření a zprostředkování tržby jiného poplatníka](#-možnost-6-pověření-a-zprostředkování-tržby-jiného-poplatníka)
8. [Přechod na ostrý produkční provoz](#-přechod-na-ostrý-produkční-provoz)
9. [Kompletní referenční tabulka datových polí tržby](#-kompletní-referenční-tabulka-datových-polí-tržby)
10. [Struktura odpovědi a chybové stavy](#-struktura-odpovědi-a-chybové-stavy)
11. [Testovací certifikáty pro Playground](#-testovací-certifikáty-pro-playground)
12. [Struktura repozitáře a sestavení ze zdrojových kódů](#-struktura-repozitáře-a-sestavení-ze-zdrojových-kódů)

---

## 🏛️ Přehled architektury

Aplikace `EetClient.exe` je samostatná nativní 64bitová Windows utilita (nevyžaduje instalaci .NET runtime). Zajišťuje kompletní kryptografii EET 2.0 (kanonikalizace `exc-c14n`, podpis `SHA256withRSA`, WS-Security hlavičky a přímé nízkoúrovňové spojení se servery Finanční správy ČR).

```text
 ┌──────────────────────────────────────────────────────────────┐
 │                    POKLADNÍ SYSTÉM (XOJO)                     │
 └──────────────┬───────────────────────────────┬───────────────┘
                │ (Možnost 1: HTTP ~0,1s)       │ (Možnost 2: Shell ~1,5s)
                ▼                               ▼
 ┌──────────────────────────────┐ ┌─────────────────────────────┐
 │ EetClient.exe (--server 8088)│ │       EetClient.exe         │
 │  • Certifikát trvale v RAM   │ │  • Jednorázové spuštění     │
 │  • Běží na pozadí Windows    │ │  • Zpracuje a ukončí se     │
 └──────────────┬───────────────┘ └─────────────┬───────────────┘
                │                               │
                └───────────────┬───────────────┘
                                │ (HTTPS SOAP v4.1 + WS-Security)
                                ▼
 ┌──────────────────────────────────────────────────────────────┐
 │              FINANČNÍ SPRÁVA ČR (EET 2.0 SERVER)             │
 │        Playground: pg.trzbyeet.gov.cz (5.145.110.163)        │
 │        Produkce:   prod.trzbyeet.gov.cz                      │
 └──────────────────────────────────────────────────────────────┘
```

---

## ⚡ Možnost 1: Běžící služba na pozadí (Doporučeno pro pokladny – odezva ~100 ms)

V tomto režimu běží `EetClient.exe` trvale na pozadí jako lokální HTTP mikroservisa. Certifikát a privátní klíč jsou **přednačteny v paměti RAM**. Při tisku účtenky nedochází k žádnému spouštění procesů ani zdržování diskem – odpověď s kódem `POK` přichází za **0,1 sekundy**.

### A. Jak službu spustit:

#### 1. Běžné spuštění v okně:
```powershell
.\EetClient.exe --server 8088 --cert "certs\CA_EET-Playground-CZ00000019.p12" --pass "aaaa1111" --pg
```

#### 2. Skryté spuštění na pozadí při startu Windows (bez okna):
```powershell
Start-Process -FilePath ".\EetClient.exe" -ArgumentList '--server 8088 --cert "certs\CA_EET-Playground-CZ00000019.p12" --pass "aaaa1111" --pg' -WindowStyle Hidden
```

---

### B. Jak volat službu z Xojo:

V Xojo importujte modul `EET2Module.xojo_code` a použijte metodu **`OdeslatTrzbuHttp`**:

```xojo
// 1. Vytvoření tržby
Var trzba As New EET2Module.EETTrzba
trzba.EicPopl = "CZ00000019"               // DIČ poplatníka
trzba.IdJednotky = 1                       // Číslo provozovny
trzba.IdPokl = "POKLADNA-1"                // Označení pokladny
trzba.PoradCis = "2026/000123"             // Číslo účtenky
trzba.CelkTrzba = 1450.00                  // Částka v Kč
trzba.PrvniZaslani = True

// 2. Bleskové odeslání přes lokální službu (odezva cca 100 ms)
Var vysledek As EET2Module.EETResult = EET2Module.OdeslatTrzbuHttp(trzba, "http://127.0.0.1:8088/eet")

// 3. Zpracování výsledku
If vysledek.Success Then
  // ÚSPĚCH -> Vytiskneme kód POK na účtenku
  TiskniUctenku(trzba, vysledek.Pok, vysledek.DatPrij)
Else
  // CHYBA / VÝPADEK SPOJENÍ
  MsgBox("Chyba EET: " + vysledek.ErrorMessage + " (Kód: " + vysledek.ErrorCode + ")")
End If
```

---

### C. Testování služby z jiných jazyků (REST API):

Služba naslouchá na standardním HTTP POST rozhraní:

#### PowerShell:
```powershell
Invoke-RestMethod -Uri "http://127.0.0.1:8088/eet" -Method Post -InFile "sample_request.json" -ContentType "application/json"
```

#### cURL:
```bash
curl -X POST http://127.0.0.1:8088/eet -H "Content-Type: application/json" -d @sample_request.json
```

#### Kontrola stavu služby (Healthcheck):
```bash
curl http://127.0.0.1:8088/status
```
*Vrátí:* `{"status":"ok","service":"EET 2.0 Bridge Trutech","mode":"playground","cert":"CN=CZ00000019"}`

---

## 🚀 Možnost 2: Volání z Xojo přes Shell (Dávkový CLI režim)

Hodí se pro jednorázové dávkové úlohy, noční uzávěrky nebo aplikace, které nechtějí udržovat proces na pozadí. Modul automaticky vytvoří bezpečný dočasný JSON soubor, spustí `EetClient.exe`, načte POK kód a dočasný soubor smaže.

```xojo
Var trzba As New EET2Module.EETTrzba
trzba.EicPopl = "CZ00000019"
trzba.IdJednotky = 1
trzba.IdPokl = "POKL-01"
trzba.PoradCis = "2026/000124"
trzba.CelkTrzba = 890.50

Var certPath As String = SpecialFolder.CurrentWorkingDirectory.Child("certs").Child("CA_EET-Playground-CZ00000019.p12").NativePath
Var certPass As String = "aaaa1111"
Var isPlayground As Boolean = True

// Spustí EetClient.exe přes Shell
Var vysledek As EET2Module.EETResult = EET2Module.OdeslatTrzbu( _
  trzba, _
  certPath, _
  certPass, _
  isPlayground _
)

If vysledek.Success Then
  MsgBox("Zaevidováno přes Shell! POK: " + vysledek.Pok)
Else
  MsgBox("Chyba: " + vysledek.ErrorMessage)
End If
```

---

## 💻 Možnost 3: Samostatné použití z příkazové řádky (CLI / PowerShell / CMD)

### Přehled všech parametrů příkazové řádky:

| Parametr | Typ | Popis | Příklad |
|---|---|---|---|
| `--server [port]` | Přepínač / Číslo | Spustí aplikaci jako pozadíovou HTTP službu (výchozí port: 8088) | `--server 8088` |
| `--cert <cesta>` | Řetězec (povinné) | Cesta k souboru certifikátu poplatníka (`.p12` nebo `.pfx`) | `--cert "certs\CA_EET-Playground-CZ00000019.p12"` |
| `--pass <heslo>` | Řetězec (povinné) | Heslo k privátnímu klíči certifikátu | `--pass "aaaa1111"` |
| `--file <cesta>` | Řetězec | Cesta k JSON souboru s údaji tržby | `--file "sample_request.json"` |
| `--data <json>` | JSON řetězec | Data tržby zadaná přímo v příkazové řádce | `--data '{"eic_popl":"CZ00000019",...}'` |
| `--pg` | Přepínač | Testovací prostředí (**Playground**) – výchozí | `--pg` |
| `--prod` | Přepínač | Ostré **produkční** prostředí Finanční správy | `--prod` |
| `--text` | Přepínač | Zobrazí výsledek jako přehlednou účtenkovou kartu | `--text` |
| `--debug` | Přepínač | Vypíše detailní milisekundové stopky a logování | `--debug` |
| `--timeout <sek>` | Číslo | Časový limit pro odpověď serveru (výchozí: 10s) | `--timeout 5` |

---

### Příklady použití v příkazové řádce:

#### 1. Standardní odeslání s přehlednou textovou kartou:
```powershell
.\EetClient.exe --cert "certs\CA_EET-Playground-CZ00000019.p12" --pass "aaaa1111" --file "sample_request.json" --pg --text
```
*Výstup:*
```text
======================================================================
              EET 2.0 - POTVRZENÍ O REGISTRACI TRŽBY                  
======================================================================
  STAV:         ÚSPĚŠNĚ ZAEVIDOVÁNO (OK)
  POK:          9c5a1e49-42ca-4cc5-b240-986a62bcb183-ff
  UUID ZPRÁVY:  27bd5c91-3f91-4fab-964e-e42c496e745f
  ČAS PŘIJETÍ:  2026-09-01T20:41:06+02:00
  REŽIM:        Testovací Playground
======================================================================
```

#### 2. Odeslání s čistým JSON výstupem (pro strojové zpracování):
```powershell
.\EetClient.exe --cert "certs\CA_EET-Playground-CZ00000019.p12" --pass "aaaa1111" --file "sample_request.json" --pg
```
*Výstup:*
```json
{
  "success": true,
  "pok": "9c5a1e49-42ca-4cc5-b240-986a62bcb183-ff",
  "uuid_zpravy": "27bd5c91-3f91-4fab-964e-e42c496e745f",
  "dat_prij": "2026-09-01T20:41:06+02:00",
  "test": true
}
```

#### 3. Odeslání dat přímo z příkazové řádky bez souboru:
```powershell
.\EetClient.exe --cert "certs\CA_EET-Playground-CZ00000019.p12" --pass "aaaa1111" --data '{"eic_popl":"CZ00000019","id_jednotky":1,"id_pokl":"POKL-1","porad_cis":"101","celk_trzba":"500.00","prvni_zaslani":true}' --pg
```

#### Návratové kódy procesu (Exit Codes):
* `0` = Tržba úspěšně zaevidována (obdržen kód POK).
* `1` = Chyba parametrů, neplatný certifikát nebo neplatný JSON.
* `2` = Chyba komunikace nebo odmítnutí serverem Finanční správy.

---

## 🔍 Možnost 4: Zkušební ověření tržby bez zápisu (`overeni = true`)

Slouží k otestování funkčnosti pokladny, formátu dat a platnosti certifikátu, **aniž by se tržba uložila do databáze Finanční správy** a započítala do obratu.

### V Xojo:
```xojo
Var trzba As New EET2Module.EETTrzba
trzba.EicPopl = "CZ00000019"
trzba.IdJednotky = 1
trzba.IdPokl = "POKL-01"
trzba.PoradCis = "TEST/001"
trzba.CelkTrzba = 100.00
trzba.Overeni = True    // <--- Zkušební ověření bez zápisu!

Var vysledek As EET2Module.EETResult = EET2Module.OdeslatTrzbuHttp(trzba)
```

### V JSON souboru:
```json
{
  "eic_popl": "CZ00000019",
  "id_jednotky": 1,
  "id_pokl": "POKL-01",
  "porad_cis": "TEST/001",
  "celk_trzba": "100.00",
  "prvni_zaslani": true,
  "overeni": true
}
```

---

## 🔄 Možnost 5: Dodatečné odeslání z offline fronty (`prvni_zaslani = false`)

Pokud dojde k výpadku internetu, pokladna vytiskne účtenku v náhradním režimu a uloží tržbu do lokální databáze/fronty. Jakmile internet naskočí, tržba se odešle s příznakem `prvni_zaslani = false` a původním časem tržby `dat_trzby`.

### V Xojo:
```xojo
Var trzba As New EET2Module.EETTrzba
trzba.EicPopl = "CZ00000019"
trzba.IdJednotky = 1
trzba.IdPokl = "POKL-01"
trzba.PoradCis = "2026/000088"
trzba.CelkTrzba = 1250.00
trzba.PrvniZaslani = False                      // <--- Opakované zaslání po výpadku!
trzba.DatTrzby = "2026-09-01T14:30:00+02:00"   // Původní datum a čas vzniku tržby

Var vysledek As EET2Module.EETResult = EET2Module.OdeslatTrzbuHttp(trzba)
```

---

## 🤝 Možnost 6: Pověření a zprostředkování tržby jiného poplatníka

Pokud poplatník eviduje tržbu jménem jiného podnikatele (např. komisionářský prodej, zprostředkování, tržiště):

```xojo
Var trzba As New EET2Module.EETTrzba
trzba.EicPopl = "CZ00000019"                   // DIČ evidujícího poplatníka (vlastník certifikátu)
trzba.EicPoverujiciho = "CZ98765432"           // DIČ zastupovaného (pověřujícího) poplatníka
trzba.PovereniVicePopl = False                 // True pokud jde o společné pověření více poplatníků
trzba.IdJednotky = 1
trzba.IdPokl = "POKL-01"
trzba.PoradCis = "2026/000555"
trzba.CelkTrzba = 3200.00

Var vysledek As EET2Module.EETResult = EET2Module.OdeslatTrzbuHttp(trzba)
```

---

## 🔴 Přechod na ostrý produkční provoz

Přechod do produkce probíhá ve 3 krocích:

### 1. Získání ostrého produkčního certifikátu:
* Poplatník se přihlásí do Daňové informační schránky plus (**DIS+**) na portálu **MOJE daně** (`https://adisspr.mfcr.cz/pmd/home`).
* V sekci evidence tržeb si vygeneruje produkční `.p12` soubor a heslo.
* V portálu si zaregistruje provozovnu a získá číslo evidenční jednotky (`id_jednotky`).

### 2. Spuštění služby v produkčním režimu:
```powershell
Start-Process .\EetClient.exe -ArgumentList '--server 8088 --cert "C:\Pokladna\cert_produkce.p12" --pass "MojeHeslo" --prod' -WindowStyle Hidden
```

### 3. Automatické směrování:
Knihovna se při parametru `--prod` automaticky připojuje na oficiální produkční endpointy Finanční správy ČR:
* `https://prod.trzbyeet.gov.cz/eet/services/EETServiceSOAP/v4`
* `https://prod.eet.spcss.cz/eet/services/EETServiceSOAP/v4`

---

## 📊 Kompletní referenční tabulka datových polí tržby

| Pole v JSON | Vlastnost v Xojo | Typ | Povinné | Popis |
|---|---|---|:---:|---|
| `eic_popl` | `EicPopl` | String | **ANO** | DIČ poplatníka (např. `"CZ00000019"`) |
| `id_jednotky` | `IdJednotky` | Integer | **ANO** | Číslo evidenční jednotky (1 – 999 999 999) |
| `id_pokl` | `IdPokl` | String | **ANO** | Označení pokladního zařízení (1–20 znaků) |
| `porad_cis` | `PoradCis` | String | **ANO** | Běžné číslo účtenky (1–25 znaků) |
| `celk_trzba` | `CelkTrzba` | String/Double | **ANO** | Celková částka platby v Kč (např. `"1250.50"`) |
| `prvni_zaslani` | `PrvniZaslani` | Boolean | **ANO** | `true` = první odeslání, `false` = opakované |
| `overeni` | `Overeni` | Boolean | Ne | `true` = zkušební ověření bez zápisu (výchozí: `false`) |
| `dat_trzby` | `DatTrzby` | String | Ne | Formát ISO 8601 např. `"2026-09-01T18:00:00+02:00"` |
| `eic_poverujiciho`| `EicPoverujiciho` | String | Ne | DIČ pověřujícího poplatníka |
| `povereni_vice_popl`| `PovereniVicePopl`| Boolean | Ne | Pověření více poplatníků |
| `urceno_cerp_zuct`| `UrcenoCerpZuct` | String/Double | Ne | Částka určená k následnému čerpání |
| `cerp_zuct` | `CerpZuct` | String/Double | Ne | Čerpaná nebo zúčtovaná částka |

---

## 📦 Struktura odpovědi a chybové stavy

### Úspěšná odpověď:
```json
{
  "success": true,
  "pok": "9c5a1e49-42ca-4cc5-b240-986a62bcb183-ff",
  "uuid_zpravy": "27bd5c91-3f91-4fab-964e-e42c496e745f",
  "dat_prij": "2026-09-01T20:41:06+02:00",
  "test": true
}
```

### Chybová odpověď:
```json
{
  "success": false,
  "error": "Podpis XML zprávy je neplatný nebo certifikát expiroval.",
  "error_code": "3",
  "test": true
}
```

---

## 🔒 Testovací certifikáty pro Playground

Složka `certs/` obsahuje oficiální certifikáty Finanční správy ČR pro testování:

* **`certs\CA_EET-Playground-CZ00000019.p12`**
  * Poplatník (DIČ): `CZ00000019`
  * Heslo: `aaaa1111`
* **`certs\CA_EET-Playground-CZ683555118.p12`**
  * Poplatník (DIČ): `CZ683555118`
  * Heslo: `aaaa1111`
* **`certs\CA_EET-Playground-CZ8551015704.p12`**
  * Poplatník (DIČ): `CZ8551015704`
  * Heslo: `aaaa1111`

---

## 🛠️ Struktura repozitáře a sestavení ze zdrojových kódů

```text
EET/
├── Program.cs                  # Zdrojový kód EET 2.0 klienta (C# / .NET 7)
├── EetClient.csproj            # Konfigurace projektu a NuGet závislostí
├── EET2Module.xojo_code        # Xojo modul pro snadnou integraci (HTTP i Shell)
├── build.bat                   # Skript pro sestavení EetClient.exe na Windows
├── build.sh                    # Skript pro sestavení na macOS / Linux (win-x64)
├── sample_request.json         # Ukázkový JSON požadavek tržby
├── CAEET_Playground_2026_v1.zip # Oficiální balíček Playground certifikátů
├── certs/                      # Rozbalené testovací certifikáty pro Playground
└── README.md                   # Tato dokumentace
```

### Sestavení vlastního `EetClient.exe`

Cílový framework projektu je `net7.0` s balíčkem `System.Security.Cryptography.Xml` (7.0.1). Pro kompilaci je potřeba nainstalované **.NET SDK** (7 nebo novější).

**Windows:**
```cmd
build.bat
```

**macOS / Linux (křížová kompilace pro Windows x64):**
```bash
./build.sh
```

Výsledný samostatný spustitelný soubor se vytvoří v `./publish/win-x64/EetClient.exe` a automaticky se zkopíruje do kořenového adresáře jako `EetClient.exe`.

> **Poznámka:** Zkompilované binární soubory (`EetClient.exe`, `EetClient.pdb`, `bin/`, `obj/`, `publish/`) a archivy (`eet.zip`) jsou vyřazeny pomocí `.gitignore`.

---

*Vytvořil Trutech s.r.o. ([www.trutech.cz](https://www.trutech.cz)) · Licence: Open-source ([MIT](LICENSE))*
