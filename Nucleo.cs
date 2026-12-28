// Lógica sin interfaz: claves, pedido de certificado, comprobaciones y prueba contra el WSAA.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Org.BouncyCastle.Asn1.Pkcs;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Cms;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Operators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.OpenSsl;
using Org.BouncyCastle.Pkcs;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Utilities.Collections;
using Org.BouncyCastle.X509;

namespace CertificadoARCA
{
    public sealed class Datos
    {
        public string RazonSocial { get; set; } = "";
        public string Cuit { get; set; } = "";
        public string Alias { get; set; } = "";
        public bool Produccion { get; set; } = true;
        public string Carpeta { get; set; } = "";

        public string CuitLimpio => Regex.Replace(Cuit ?? "", @"\D", "");
        public string ArchivoClave => Path.Combine(Carpeta, Alias + ".key");
        public string ArchivoPedido => Path.Combine(Carpeta, Alias + ".csr");
        public string ArchivoCertificado => Path.Combine(Carpeta, Alias + ".crt");
    }

    public sealed class ResultadoCertificado
    {
        public bool CorrespondeAClave;
        public bool CorrespondeACuit;
        public DateTime Desde;
        public DateTime Hasta;
        public string Sujeto = "";
        public string Emisor = "";
        /// <summary>El ambiente lo determina quien lo emitió: la autoridad de prueba se llama «Computadores Test».</summary>
        public bool DeProduccion => Emisor.IndexOf("Test", StringComparison.OrdinalIgnoreCase) < 0;
        public bool Vigente => DateTime.Now >= Desde && DateTime.Now <= Hasta;
        public bool Ok => CorrespondeAClave && CorrespondeACuit && Vigente;
    }

    public static class Nucleo
    {
        public static bool CuitValido(string cuit)
        {
            var d = Regex.Replace(cuit ?? "", @"\D", "");
            if (d.Length != 11) return false;
            int[] peso = { 5, 4, 3, 2, 7, 6, 5, 4, 3, 2 };
            int suma = 0;
            for (int i = 0; i < 10; i++) suma += (d[i] - '0') * peso[i];
            int dv = 11 - suma % 11;
            if (dv == 11) dv = 0;
            return dv < 10 && dv == d[10] - '0';
        }

        /// <summary>Devuelve el texto de error, o null si los datos están completos.</summary>
        public static string Validar(Datos d)
        {
            if (string.IsNullOrWhiteSpace(d.RazonSocial)) return "Falta la razón social.";
            if (!CuitValido(d.Cuit)) return "La CUIT no es válida (11 dígitos, con dígito verificador correcto).";
            if (!Regex.IsMatch(d.Alias ?? "", @"^[A-Za-z0-9]{3,50}$"))
                return "El alias debe tener entre 3 y 50 letras o números, sin espacios ni símbolos.";
            if (string.IsNullOrWhiteSpace(d.Carpeta)) return "Falta la carpeta donde guardar los archivos.";
            return null;
        }

        /// <summary>
        /// Crea la clave privada (si no existe) y el pedido de certificado. Nunca pisa una clave existente:
        /// si ya está, se reutiliza. Devuelve true si la clave es nueva.
        /// </summary>
        public static bool GenerarPedido(Datos d)
        {
            var error = Validar(d);
            if (error != null) throw new InvalidOperationException(error);
            Directory.CreateDirectory(d.Carpeta);

            AsymmetricCipherKeyPair par;
            bool nueva = !File.Exists(d.ArchivoClave);
            if (nueva)
            {
                var gen = new RsaKeyPairGenerator();
                gen.Init(new KeyGenerationParameters(new SecureRandom(), 2048));
                par = gen.GenerateKeyPair();
                using (var fs = new FileStream(d.ArchivoClave, FileMode.CreateNew))
                using (var w = new StreamWriter(fs, new ASCIIEncoding()))
                    new PemWriter(w).WriteObject(par.Private);
            }
            else par = LeerClave(d.ArchivoClave);

            var oids = new[] { X509Name.C, X509Name.O, X509Name.CN, X509Name.SerialNumber };
            var valores = new[] { "AR", d.RazonSocial.Trim(), d.Alias, "CUIT " + d.CuitLimpio };
            var sujeto = new X509Name(oids.ToList(), valores.ToList());
            var pedido = new Pkcs10CertificationRequest(
                new Asn1SignatureFactory("SHA256WITHRSA", par.Private), sujeto, par.Public, null);
            using (var w = new StreamWriter(d.ArchivoPedido, false, new ASCIIEncoding()))
                new PemWriter(w).WriteObject(pedido);
            return nueva;
        }

        public static AsymmetricCipherKeyPair LeerClave(string archivo)
        {
            using (var r = new StreamReader(archivo))
            {
                var o = new PemReader(r).ReadObject();
                if (o is AsymmetricCipherKeyPair par) return par;
                if (o is RsaPrivateCrtKeyParameters priv)
                    return new AsymmetricCipherKeyPair(
                        new RsaKeyParameters(false, priv.Modulus, priv.PublicExponent), priv);
                throw new InvalidDataException("El archivo de clave no es una clave privada RSA sin contraseña.");
            }
        }

        public static X509Certificate LeerCertificado(string archivo)
        {
            var cert = new X509CertificateParser().ReadCertificate(File.ReadAllBytes(archivo));
            if (cert == null) throw new InvalidDataException("El archivo no contiene un certificado.");
            return cert;
        }

        public static ResultadoCertificado Comprobar(string archivoCert, string archivoClave, string cuit)
        {
            var cert = LeerCertificado(archivoCert);
            var publicaCert = (RsaKeyParameters)cert.GetPublicKey();
            var publicaClave = (RsaKeyParameters)LeerClave(archivoClave).Public;
            var serial = cert.SubjectDN.GetValueList(X509Name.SerialNumber).Cast<string>().FirstOrDefault() ?? "";
            return new ResultadoCertificado
            {
                CorrespondeAClave = publicaCert.Modulus.Equals(publicaClave.Modulus),
                CorrespondeACuit = Regex.Replace(serial, @"\D", "") == Regex.Replace(cuit ?? "", @"\D", ""),
                Desde = cert.NotBefore.ToLocalTime(),
                Hasta = cert.NotAfter.ToLocalTime(),
                Sujeto = cert.SubjectDN.ToString(),
                Emisor = cert.IssuerDN.ToString()
            };
        }

        public static string UrlWsaa(bool produccion) => produccion
            ? "https://wsaa.afip.gov.ar/ws/services/LoginCms"
            : "https://wsaahomo.afip.gov.ar/ws/services/LoginCms";

        /// <summary>Arma el pedido de ticket para el servicio y lo firma (CMS en Base64).</summary>
        public static string FirmarPedidoTicket(Datos d, string servicio)
        {
            var ahora = DateTimeOffset.Now;
            const string f = "yyyy-MM-ddTHH:mm:sszzz";
            var xml =
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><loginTicketRequest version=\"1.0\"><header>" +
                "<uniqueId>" + (uint)(ahora.ToUnixTimeSeconds()) + "</uniqueId>" +
                "<generationTime>" + ahora.AddMinutes(-10).ToString(f, CultureInfo.InvariantCulture) + "</generationTime>" +
                "<expirationTime>" + ahora.AddMinutes(10).ToString(f, CultureInfo.InvariantCulture) + "</expirationTime>" +
                "</header><service>" + servicio + "</service></loginTicketRequest>";

            var cert = LeerCertificado(d.ArchivoCertificado);
            var clave = LeerClave(d.ArchivoClave).Private;
            var gen = new CmsSignedDataGenerator();
            gen.AddSigner(clave, cert, CmsSignedGenerator.DigestSha256);
            gen.AddCertificates(CollectionUtilities.CreateStore(new[] { cert }));
            var firmado = gen.Generate(new CmsProcessableByteArray(Encoding.UTF8.GetBytes(xml)), true);
            return Convert.ToBase64String(firmado.GetEncoded());
        }

        /// <summary>Pide un ticket de acceso. Devuelve (ok, mensaje). No guarda ni muestra el ticket.</summary>
        public static (bool ok, string mensaje) ProbarConexion(Datos d, string servicio = "wsfe")
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var sobre =
                "<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\" " +
                "xmlns:w=\"http://wsaa.view.sua.dvadac.desein.afip.gov\"><soapenv:Header/><soapenv:Body>" +
                "<w:loginCms><w:in0>" + FirmarPedidoTicket(d, servicio) + "</w:in0></w:loginCms>" +
                "</soapenv:Body></soapenv:Envelope>";
            var pedido = (HttpWebRequest)WebRequest.Create(UrlWsaa(d.Produccion));
            pedido.Method = "POST";
            pedido.ContentType = "text/xml; charset=utf-8";
            pedido.Headers.Add("SOAPAction", "\"\"");
            pedido.Timeout = 30000;
            var cuerpo = Encoding.UTF8.GetBytes(sobre);
            string respuesta;
            try
            {
                using (var s = pedido.GetRequestStream()) s.Write(cuerpo, 0, cuerpo.Length);
                using (var r = (HttpWebResponse)pedido.GetResponse())
                using (var sr = new StreamReader(r.GetResponseStream())) respuesta = sr.ReadToEnd();
            }
            catch (WebException ex) when (ex.Response != null)
            {
                using (var sr = new StreamReader(ex.Response.GetResponseStream())) respuesta = sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                return (false, "No se pudo llegar a ARCA: " + ex.Message);
            }

            if (respuesta.Contains("loginCmsReturn"))
                return (true, "ARCA entregó el ticket de acceso: el certificado funciona para facturar.");
            var falla = Regex.Match(respuesta, @"<faultstring[^>]*>(.*?)</faultstring>", RegexOptions.Singleline);
            var texto = falla.Success ? WebUtility.HtmlDecode(falla.Groups[1].Value) : "respuesta no reconocida";
            if (respuesta.Contains("alreadyAuthenticated"))
                return (true, "El certificado funciona. ARCA ya tiene un ticket vigente para este certificado.");
            if (respuesta.Contains("notAuthorized"))
                return (false, "El certificado es válido pero todavía no está asociado a Facturación Electrónica (paso 4).\r\n" + texto);
            return (false, "ARCA rechazó el pedido: " + texto);
        }
    }
}
