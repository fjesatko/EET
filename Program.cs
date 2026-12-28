// ============================================================================
// EET 2.0 (v4) Client Library & CLI
// Copyright (c) Trutech 2026. Všechna práva vyhrazena.
// ============================================================================

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Xml;

namespace Eet2Client
{
    public class EetRequest
    {
        [JsonPropertyName("eic_popl")] public string EicPopl { get; set; }
        [JsonPropertyName("id_jednotky")] public int IdJednotky { get; set; }
        [JsonPropertyName("id_pokl")] public string IdPokl { get; set; }
        [JsonPropertyName("porad_cis")] public string PoradCis { get; set; }
        [JsonPropertyName("celk_trzba")] public string CelkTrzba { get; set; }
        [JsonPropertyName("prvni_zaslani")] public bool PrvniZaslani { get; set; } = true;
        [JsonPropertyName("overeni")] public bool Overeni { get; set; } = false;
        [JsonPropertyName("eic_poverujiciho")] public string EicPoverujiciho { get; set; }
        [JsonPropertyName("povereni_vice_popl")] public bool? PovereniVicePopl { get; set; }
        [JsonPropertyName("urceno_cerp_zuct")] public string UrcenoCerpZuct { get; set; }
        [JsonPropertyName("cerp_zuct")] public string CerpZuct { get; set; }
        [JsonPropertyName("dat_trzby")] public string DatTrzby { get; set; }
    }

    public class EetResult
    {
        [JsonPropertyName("success")] public bool Success { get; set; }
        [JsonPropertyName("pok"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string Pok { get; set; }
        [JsonPropertyName("uuid_zpravy"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string UuidZpravy { get; set; }
        [JsonPropertyName("dat_prij"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string DatPrij { get; set; }
        [JsonPropertyName("test")] public bool Test { get; set; }
        [JsonPropertyName("error"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string Error { get; set; }
        [JsonPropertyName("error_code"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string ErrorCode { get; set; }
        [JsonPropertyName("raw_response"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string RawResponse { get; set; }
    }

    public class WssSignedXml : SignedXml
    {
        private readonly XmlElement _bodyElement;

        public WssSignedXml(XmlDocument document, XmlElement bodyElement) : base(document)
        {
            _bodyElement = bodyElement;
        }

        public override XmlElement GetIdElement(XmlDocument document, string idValue)
        {
            if (idValue == "id-body" && _bodyElement != null) return _bodyElement;
            return base.GetIdElement(document, idValue)
                ?? (XmlElement)document.GetElementsByTagName("soapenv:Body")[0];
        }
    }

    class Program
    {
        static async Task<int> Main(string[] args)
        {
            string certPath = null;
            string certPass = "";
            string dataJson = null;
            string dataFile = null;
            bool isPlayground = true;
            int timeoutSeconds = 10;
            bool debug = false;
            bool formatText = false;
            bool isServer = false;
            int serverPort = 8088;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--cert" && i + 1 < args.Length) certPath = args[++i];
                else if (args[i] == "--pass" && i + 1 < args.Length) certPass = args[++i];
                else if (args[i] == "--data" && i + 1 < args.Length) dataJson = args[++i];
                else if (args[i] == "--file" && i + 1 < args.Length) dataFile = args[++i];
                else if (args[i] == "--timeout" && i + 1 < args.Length) int.TryParse(args[++i], out timeoutSeconds);
                else if (args[i] == "--prod") isPlayground = false;
                else if (args[i] == "--pg") isPlayground = true;
                else if (args[i] == "--debug") debug = true;
                else if (args[i] == "--text") formatText = true;
                else if (args[i] == "--server")
                {
                    isServer = true;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out int p))
                    {
                        serverPort = p;
                        i++;
                    }
                }
            }

            if (isServer)
            {
                if (string.IsNullOrEmpty(certPath))
                {
                    Console.WriteLine("Chyba: Pro spuštění serveru zadejte certifikát: EetClient.exe --server [port] --cert <cesta.p12> --pass <heslo> [--pg | --prod]");
                    return 1;
                }
                return await RunServerAsync(certPath, certPass, isPlayground, serverPort, timeoutSeconds, debug);
            }

            if (dataFile != null && File.Exists(dataFile))
            {
                dataJson = File.ReadAllText(dataFile);
            }

            if (string.IsNullOrEmpty(certPath) || string.IsNullOrEmpty(dataJson))
            {
                var helpResult = new EetResult
                {
                    Success = false,
                    Error = "Použití:\n  1. CLI:    EetClient.exe --cert <cesta.p12> --pass <heslo> (--data <json> | --file <cesta.json>) [--pg | --prod] [--text]\n  2. Služba: EetClient.exe --server [port] --cert <cesta.p12> --pass <heslo> [--pg | --prod]"
                };
                Console.WriteLine(JsonSerializer.Serialize(helpResult, new JsonSerializerOptions { WriteIndented = true }));
                return 1;
            }

            try
            {
                var req = JsonSerializer.Deserialize<EetRequest>(dataJson);
                if (req == null)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new EetResult { Success = false, Error = "Neplatný JSON formát tržby." }, new JsonSerializerOptions { WriteIndented = true }));
                    return 1;
                }

                var endpoints = isPlayground
                    ? new[] {
                        new { Url = "https://pg.trzbyeet.gov.cz/eet/services/EETServiceSOAP/v4", Host = "pg.trzbyeet.gov.cz" }
                    }
                    : new[] {
                        new { Url = "https://prod.trzbyeet.gov.cz/eet/services/EETServiceSOAP/v4", Host = "prod.trzbyeet.gov.cz" },
                        new { Url = "https://prod.eet.spcss.cz/eet/services/EETServiceSOAP/v4", Host = "prod.eet.spcss.cz" }
                    };

                EetResult result = null;
                Exception lastException = null;

                foreach (var ep in endpoints)
                {
                    try
                    {
                        result = await SendEetMessageAsync(req, certPath, certPass, ep.Url, ep.Host, timeoutSeconds, debug);
                        if (result != null && result.Success) break;
                    }
                    catch (Exception ex)
                    {
                        if (debug) Console.Error.WriteLine($"[CHYBA SPOJENÍ] {ep.Url}: {ex.Message}");
                        lastException = ex;
                    }
                }

                if (result == null)
                {
                    result = new EetResult
                    {
                        Success = false,
                        Error = lastException?.Message ?? "Nepodařilo se připojit k žádnému EET serveru."
                    };
                }

                if (formatText)
                {
                    PrintFormattedResult(result);
                }
                else
                {
                    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
                }

                return result.Success ? 0 : 2;
            }
            catch (Exception ex)
            {
                var errResult = new EetResult
                {
                    Success = false,
                    Error = ex.Message
                };
                if (formatText) PrintFormattedResult(errResult);
                else Console.WriteLine(JsonSerializer.Serialize(errResult, new JsonSerializerOptions { WriteIndented = true }));
                return 1;
            }
        }

        static async Task<int> RunServerAsync(string certPath, string certPass, bool isPlayground, int port, int timeoutSeconds, bool debug)
        {
            if (!File.Exists(certPath))
            {
                Console.WriteLine($"Chyba: Certifikát nebyl nalezen: {certPath}");
                return 1;
            }

            X509Certificate2 cert = null;
            RSA signingKey = null;

            try
            {
                cert = new X509Certificate2(certPath, certPass, X509KeyStorageFlags.EphemeralKeySet);
            }
            catch
            {
                cert = new X509Certificate2(certPath, certPass, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.UserKeySet);
            }

            try
            {
                using var privKey = cert.GetRSAPrivateKey();
                var rsaParams = privKey.ExportParameters(true);
                var memRsa = RSA.Create();
                memRsa.ImportParameters(rsaParams);
                signingKey = memRsa;
            }
            catch
            {
                signingKey = cert.GetRSAPrivateKey();
            }

            var endpoint = isPlayground
                ? "https://pg.trzbyeet.gov.cz/eet/services/EETServiceSOAP/v4"
                : "https://prod.trzbyeet.gov.cz/eet/services/EETServiceSOAP/v4";

            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Prefixes.Add($"http://localhost:{port}/");

            try
            {
                listener.Start();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Chyba při spuštění HTTP serveru na portu {port}: {ex.Message}");
                return 1;
            }

            Console.WriteLine("======================================================================");
            Console.WriteLine("    EET 2.0 (v4) - VYSOKORYCHLOSTNÍ HTTP POZADÍOVÁ SLUŽBA             ");
            Console.WriteLine("    Copyright (c) Trutech 2026. Všechna práva vyhrazena.              ");
            Console.WriteLine("======================================================================");
            Console.WriteLine($"  STAV:         Aktivní (připraveno k odbavení účtenek)");
            Console.WriteLine($"  HTTP ADRESA:  http://127.0.0.1:{port}/eet");
            Console.WriteLine($"  CERTIFIKÁT:   {cert.Subject} (trvale v paměti RAM)");
            Console.WriteLine($"  REŽIM:        {(isPlayground ? "Testovací Playground" : "Ostrá Produkce")}");
            Console.WriteLine($"  ODEZVA:       Blesková (cca 0,1 - 0,2 s na účtenku)");
            Console.WriteLine("======================================================================");
            Console.WriteLine("Stiskněte Ctrl+C pro ukončení služby.\n");

            while (listener.IsListening)
            {
                try
                {
                    var ctx = await listener.GetContextAsync();
                    _ = Task.Run(async () =>
                    {
                        var req = ctx.Request;
                        var resp = ctx.Response;
                        resp.Headers.Add("Access-Control-Allow-Origin", "*");

                        if (req.HttpMethod == "OPTIONS")
                        {
                            resp.StatusCode = 204;
                            resp.Close();
                            return;
                        }

                        if (req.HttpMethod == "GET")
                        {
                            var statusObj = new
                            {
                                status = "ok",
                                service = "EET 2.0 Bridge Trutech",
                                mode = isPlayground ? "playground" : "production",
                                cert = cert.Subject
                            };
                            var statusBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(statusObj));
                            resp.ContentType = "application/json; charset=utf-8";
                            resp.ContentLength64 = statusBytes.Length;
                            await resp.OutputStream.WriteAsync(statusBytes);
                            resp.Close();
                            return;
                        }

                        if (req.HttpMethod == "POST")
                        {
                            using var reader = new StreamReader(req.InputStream, req.ContentEncoding);
                            string body = await reader.ReadToEndAsync();

                            EetResult eetRes;
                            try
                            {
                                var eetReq = JsonSerializer.Deserialize<EetRequest>(body);
                                if (eetReq == null)
                                {
                                    eetRes = new EetResult { Success = false, Error = "Neplatná JSON data tržby." };
                                }
                                else
                                {
                                    eetRes = await SendEetMessagePreloadedAsync(eetReq, cert, signingKey, endpoint, timeoutSeconds, debug);
                                }
                            }
                            catch (Exception ex)
                            {
                                eetRes = new EetResult { Success = false, Error = ex.Message };
                            }

                            var respBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(eetRes, new JsonSerializerOptions { WriteIndented = false }));
                            resp.ContentType = "application/json; charset=utf-8";
                            resp.ContentLength64 = respBytes.Length;
                            await resp.OutputStream.WriteAsync(respBytes);
                            resp.Close();

                            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Tržba zaevidována -> {(eetRes.Success ? "POK: " + eetRes.Pok : "CHYBA: " + eetRes.Error)}");
                        }
                    });
                }
                catch
                {
                    if (!listener.IsListening) break;
                }
            }

            return 0;
        }

        static void PrintFormattedResult(EetResult result)
        {
            Console.WriteLine("======================================================================");
            Console.WriteLine("              EET 2.0 - POTVRZENÍ O REGISTRACI TRŽBY                  ");
            Console.WriteLine("======================================================================");
            if (result.Success)
            {
                Console.WriteLine($"  STAV:         ÚSPĚŠNĚ ZAEVIDOVÁNO (OK)");
                Console.WriteLine($"  POK:          {result.Pok}");
                Console.WriteLine($"  UUID ZPRÁVY:  {result.UuidZpravy}");
                Console.WriteLine($"  ČAS PŘIJETÍ:  {result.DatPrij}");
                Console.WriteLine($"  REŽIM:        {(result.Test ? "Testovací Playground" : "Produkce")}");
            }
            else
            {
                Console.WriteLine($"  STAV:         CHYBA REGISTRACE");
                if (!string.IsNullOrEmpty(result.ErrorCode)) Console.WriteLine($"  KÓD CHYBY:    {result.ErrorCode}");
                Console.WriteLine($"  POPIS CHYBY:  {result.Error}");
            }
            Console.WriteLine("======================================================================");
        }

        public static async Task<EetResult> SendEetMessageAsync(EetRequest req, string certPath, string certPass, string endpoint, string hostHeader, int timeoutSeconds, bool debug)
        {
            if (!File.Exists(certPath))
            {
                return new EetResult { Success = false, Error = $"Certifikát nebyl nalezen: {certPath}" };
            }

            X509Certificate2 cert;
            try
            {
                cert = new X509Certificate2(certPath, certPass, X509KeyStorageFlags.EphemeralKeySet);
            }
            catch
            {
                cert = new X509Certificate2(certPath, certPass, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.UserKeySet);
            }

            RSA signingKey;
            try
            {
                using var privKey = cert.GetRSAPrivateKey();
                var rsaParams = privKey.ExportParameters(true);
                var memRsa = RSA.Create();
                memRsa.ImportParameters(rsaParams);
                signingKey = memRsa;
            }
            catch
            {
                signingKey = cert.GetRSAPrivateKey();
            }

            return await SendEetMessagePreloadedAsync(req, cert, signingKey, endpoint, timeoutSeconds, debug);
        }

        public static async Task<EetResult> SendEetMessagePreloadedAsync(EetRequest req, X509Certificate2 cert, RSA signingKey, string endpoint, int timeoutSeconds, bool debug)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (debug) Console.Error.WriteLine($"[{sw.ElapsedMilliseconds} ms] Začátek SendEetMessagePreloadedAsync");

            string uuid = Guid.NewGuid().ToString();
            string datOdesl = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            string datTrzby = string.IsNullOrEmpty(req.DatTrzby) ? datOdesl : req.DatTrzby;

            // 1. Sestavení parametrů a XML těla EET 2.0 (v4)
            var sbData = new StringBuilder();
            sbData.Append($@" eic_popl=""{req.EicPopl}""");
            if (!string.IsNullOrEmpty(req.EicPoverujiciho)) sbData.Append($@" eic_poverujiciho=""{req.EicPoverujiciho}""");
            if (req.PovereniVicePopl.HasValue) sbData.Append($@" povereni_vice_popl=""{req.PovereniVicePopl.Value.ToString().ToLower()}""");
            sbData.Append($@" id_jednotky=""{req.IdJednotky}""");
            sbData.Append($@" id_pokl=""{req.IdPokl}""");
            sbData.Append($@" porad_cis=""{req.PoradCis}""");
            sbData.Append($@" dat_trzby=""{datTrzby}""");
            sbData.Append($@" celk_trzba=""{req.CelkTrzba}""");
            if (!string.IsNullOrEmpty(req.UrcenoCerpZuct)) sbData.Append($@" urceno_cerp_zuct=""{req.UrcenoCerpZuct}""");
            if (!string.IsNullOrEmpty(req.CerpZuct)) sbData.Append($@" cerp_zuct=""{req.CerpZuct}""");

            string soapTemplate = $@"<soapenv:Envelope xmlns:soapenv=""http://schemas.xmlsoap.org/soap/envelope/"" xmlns:wsu=""http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd"">
  <soapenv:Header/>
  <soapenv:Body wsu:Id=""id-body"">
    <Trzba xmlns=""http://fs.gov.cz/eet/schema/v4"">
      <Hlavicka uuid_zpravy=""{uuid}"" dat_odesl=""{datOdesl}"" prvni_zaslani=""{req.PrvniZaslani.ToString().ToLower()}""{(req.Overeni ? " overeni=\"true\"" : "")}/>
      <Data{sbData}/>
    </Trzba>
  </soapenv:Body>
</soapenv:Envelope>";

            var xmlDoc = new XmlDocument { PreserveWhitespace = true };
            xmlDoc.LoadXml(soapTemplate);

            var bodyElem = (XmlElement)xmlDoc.GetElementsByTagName("soapenv:Body")[0];

            // 2. Podpis elementu Body pomocí WssSignedXml
            var signedXml = new WssSignedXml(xmlDoc, bodyElem)
            {
                SigningKey = signingKey
            };
            signedXml.SignedInfo.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
            signedXml.SignedInfo.SignatureMethod = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256";

            var reference = new Reference { Uri = "#id-body" };
            reference.AddTransform(new XmlDsigExcC14NTransform());
            reference.DigestMethod = "http://www.w3.org/2001/04/xmlenc#sha256";
            signedXml.AddReference(reference);

            var keyInfo = new KeyInfo();
            var bstId = "BST-" + Guid.NewGuid().ToString("N");
            var keyInfoData = xmlDoc.CreateElement("wsse", "SecurityTokenReference", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd");
            var refElem = xmlDoc.CreateElement("wsse", "Reference", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd");
            refElem.SetAttribute("URI", "#" + bstId);
            refElem.SetAttribute("ValueType", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-x509-token-profile-1.0#X509v3");
            keyInfoData.AppendChild(refElem);
            keyInfo.AddClause(new KeyInfoNode(keyInfoData));
            signedXml.KeyInfo = keyInfo;

            signedXml.ComputeSignature();
            var xmlDigitalSignature = signedXml.GetXml();

            if (debug) Console.Error.WriteLine($"[{sw.ElapsedMilliseconds} ms] XML podepsáno");

            // 3. Vložení WS-Security hlavičky
            var header = xmlDoc.GetElementsByTagName("soapenv:Header")[0];
            var secElem = xmlDoc.CreateElement("wsse", "Security", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd");
            var bstElem = xmlDoc.CreateElement("wsse", "BinarySecurityToken", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd");
            bstElem.SetAttribute("wsu:Id", bstId);
            bstElem.SetAttribute("ValueType", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-x509-token-profile-1.0#X509v3");
            bstElem.SetAttribute("EncodingType", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary");
            bstElem.InnerText = Convert.ToBase64String(cert.RawData);

            secElem.AppendChild(bstElem);
            secElem.AppendChild(xmlDoc.ImportNode(xmlDigitalSignature, true));
            header.AppendChild(secElem);

            // 4. Odeslání na server Finanční správy
            var uri = new Uri(endpoint);
            var socketsHandler = new SocketsHttpHandler
            {
                ConnectCallback = async (context, cancellationToken) =>
                {
                    var port = context.DnsEndPoint.Port;
                    var host = context.DnsEndPoint.Host;
                    
                    IPAddress targetIp;
                    if (host.Contains("pg.trzbyeet.gov.cz") || host.Contains("pg.eet.spcss.cz"))
                    {
                        targetIp = IPAddress.Parse("5.145.110.163");
                    }
                    else
                    {
                        var addrs = await Dns.GetHostAddressesAsync(host, cancellationToken);
                        targetIp = addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addrs.First();
                    }

                    if (debug) Console.Error.WriteLine($"[{sw.ElapsedMilliseconds} ms] Připojuji socket na {targetIp}:{port}");

                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(targetIp, port), cancellationToken);
                        if (debug) Console.Error.WriteLine($"[{sw.ElapsedMilliseconds} ms] Socket připojen");
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                },
                SslOptions = new SslClientAuthenticationOptions
                {
                    TargetHost = uri.Host,
                    CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                    RemoteCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => true
                }
            };

            using var http = new HttpClient(socketsHandler);
            http.Timeout = TimeSpan.FromSeconds(timeoutSeconds);

            var reqMsg = new HttpRequestMessage(HttpMethod.Post, endpoint);
            reqMsg.Content = new StringContent(xmlDoc.OuterXml, Encoding.UTF8, "text/xml");
            reqMsg.Content.Headers.Add("SOAPAction", "\"http://fs.gov.cz/eet/services/EETServiceSOAP/v4/OdeslaniTrzby\"");

            if (debug) Console.Error.WriteLine($"[{sw.ElapsedMilliseconds} ms] Odesílám HTTP POST na {endpoint}");

            var response = await http.SendAsync(reqMsg);
            if (debug) Console.Error.WriteLine($"[{sw.ElapsedMilliseconds} ms] Odpověď HTTP {response.StatusCode} přijata");

            string respXmlStr = await response.Content.ReadAsStringAsync();

            // 5. Parsování odpovědi ze SOAP XML
            var respDoc = new XmlDocument();
            respDoc.LoadXml(respXmlStr);

            var potvrzeni = (XmlElement)respDoc.SelectSingleNode("//*[local-name()='Potvrzeni']");
            if (potvrzeni != null)
            {
                var pok = potvrzeni.GetAttribute("pok");
                var test = potvrzeni.GetAttribute("test") == "true";
                var hlavicka = (XmlElement)respDoc.SelectSingleNode("//*[local-name()='Hlavicka']");
                var datPrij = hlavicka?.GetAttribute("dat_prij");
                var uuidResp = hlavicka?.GetAttribute("uuid_zpravy");
                if (string.IsNullOrEmpty(uuidResp)) uuidResp = uuid;

                if (debug) Console.Error.WriteLine($"[{sw.ElapsedMilliseconds} ms] Hotovo. POK: {pok}");

                return new EetResult
                {
                    Success = true,
                    Pok = pok,
                    UuidZpravy = uuidResp,
                    DatPrij = datPrij,
                    Test = test,
                    RawResponse = debug ? respXmlStr : null
                };
            }

            var chyba = (XmlElement)respDoc.SelectSingleNode("//*[local-name()='Chyba']");
            if (chyba != null)
            {
                return new EetResult
                {
                    Success = false,
                    ErrorCode = chyba.GetAttribute("kod"),
                    Error = chyba.InnerText
                };
            }

            return new EetResult
            {
                Success = false,
                Error = "Neočekávaná odpověď serveru (chybí Potvrzeni i Chyba element).",
                RawResponse = debug ? respXmlStr : null
            };
        }
    }
}
