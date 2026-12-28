// Navegador embebido (WebView2) para la web de ARCA. El usuario ingresa su clave fiscal en la página
// real; el programa no la lee ni la guarda.
using System;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CertificadoARCA
{
    public sealed class Navegador : UserControl
    {
        public const string UrlLogin = "https://auth.afip.gob.ar/contribuyente_/login.xhtml";
        public const string UrlVerCertificado = "https://serviciosweb.afip.gob.ar/clavefiscal/adminrel/verCertificado.aspx";

        readonly TabControl pestanias = new TabControl { Dock = DockStyle.Fill };
        CoreWebView2Environment entorno;

        /// <summary>Carpeta y nombre con que se guardan las descargas de certificados.</summary>
        public Func<string> DestinoCertificado;
        public event Action<string> CertificadoDescargado;
        public event Action<string> Aviso;

        public Navegador() { Controls.Add(pestanias); }

        WebView2 Actual => pestanias.SelectedTab?.Controls.Count > 0 ? (WebView2)pestanias.SelectedTab.Controls[0] : null;

        public async Task IniciarAsync()
        {
            if (entorno != null) return;
            var datos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                     "CertificadoARCA", "webview");
            CoreWebView2Environment.SetLoaderDllFolderPath(Program.CarpetaNativa());
            entorno = await CoreWebView2Environment.CreateAsync(null, datos);
            var vista = await NuevaPestaniaAsync();
            vista.CoreWebView2.Navigate(UrlLogin);
        }

        async Task<WebView2> NuevaPestaniaAsync()
        {
            var vista = new WebView2 { Dock = DockStyle.Fill };
            var pagina = new TabPage("ARCA");
            pagina.Controls.Add(vista);
            pestanias.TabPages.Add(pagina);
            pestanias.SelectedTab = pagina;
            await vista.EnsureCoreWebView2Async(entorno);
            var core = vista.CoreWebView2;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.DocumentTitleChanged += (s, e) =>
            {
                var t = core.DocumentTitle ?? "ARCA";
                pagina.Text = t.Length > 30 ? t.Substring(0, 30) + "…" : t;
            };
            // Los servicios de ARCA se abren en ventanas nuevas: cada una pasa a ser una pestaña.
            core.NewWindowRequested += async (s, e) =>
            {
                var espera = e.GetDeferral();
                try
                {
                    var nueva = await NuevaPestaniaAsync();
                    e.NewWindow = nueva.CoreWebView2;
                    e.Handled = true;
                }
                finally { espera.Complete(); }
            };
            core.WindowCloseRequested += (s, e) =>
            {
                if (pestanias.TabCount > 1) { pestanias.TabPages.Remove(pagina); vista.Dispose(); }
            };
            core.DownloadStarting += AlDescargar;
            return vista;
        }

        void AlDescargar(object sender, CoreWebView2DownloadStartingEventArgs e)
        {
            var nombre = Path.GetFileName(e.ResultFilePath) ?? "";
            var ext = Path.GetExtension(nombre).ToLowerInvariant();
            if (ext != ".crt" && ext != ".cer" && ext != ".pem") return;   // otras descargas, sin cambios
            var destino = DestinoCertificado?.Invoke();
            if (destino == null) return;
            // Se baja a un archivo aparte; la pantalla principal lo comprueba antes de reemplazar nada.
            var temporal = destino + ".descarga";
            if (File.Exists(temporal)) File.Delete(temporal);
            e.ResultFilePath = temporal;
            e.Handled = true;
            var descarga = e.DownloadOperation;
            descarga.StateChanged += (s, a) =>
            {
                if (descarga.State == CoreWebView2DownloadState.Completed)
                    BeginInvoke(new Action(() => CertificadoDescargado?.Invoke(temporal)));
            };
        }

        public void Ir(string url) => Actual?.CoreWebView2.Navigate(url);
        public void Atras() { if (Actual?.CoreWebView2.CanGoBack == true) Actual.CoreWebView2.GoBack(); }

        /// <summary>Pone el archivo en el primer campo de selección de archivos de la página (o de sus marcos).</summary>
        public async Task<bool> CargarArchivoAsync(string archivo)
        {
            var core = Actual?.CoreWebView2;
            if (core == null || !File.Exists(archivo)) return false;
            var json = new JavaScriptSerializer();
            const string buscar =
                "(function f(d){var i=d.querySelector('input[type=file]');if(i)return i;" +
                "for(var m of d.querySelectorAll('iframe,frame')){try{var r=f(m.contentDocument);if(r)return r;}catch(e){}}" +
                "return null;})(document)";
            var respuesta = await core.CallDevToolsProtocolMethodAsync(
                "Runtime.evaluate", json.Serialize(new { expression = buscar }));
            var objeto = System.Text.RegularExpressions.Regex.Match(respuesta, "\"objectId\":\"((?:\\\\.|[^\"])*)\"");
            if (!objeto.Success) return false;
            var id = json.Deserialize<string>("\"" + objeto.Groups[1].Value + "\"");
            await core.CallDevToolsProtocolMethodAsync(
                "DOM.setFileInputFiles", json.Serialize(new { files = new[] { archivo }, objectId = id }));
            return true;
        }

        /// <summary>Guarda el HTML de la pantalla sin valores de campos ni scripts, para ajustar la automatización.</summary>
        public async Task GuardarEstructuraAsync(string carpeta)
        {
            var core = Actual?.CoreWebView2;
            if (core == null) return;
            const string limpiar =
                "(function f(d){var c=d.documentElement.cloneNode(true);" +
                "c.querySelectorAll('script,style,noscript').forEach(n=>n.remove());" +
                "c.querySelectorAll('input,textarea').forEach(n=>{n.removeAttribute('value');n.textContent='';});" +
                "var t='<!-- '+d.location.origin+d.location.pathname+' -->\\n'+c.outerHTML;" +
                "for(var m of d.querySelectorAll('iframe,frame')){try{t+='\\n<!-- MARCO -->\\n'+f(m.contentDocument);}catch(e){}}" +
                "return t;})(document)";
            var json = await core.ExecuteScriptAsync(limpiar);
            var html = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<string>(json);
            Directory.CreateDirectory(carpeta);
            var archivo = Path.Combine(carpeta, "pantalla_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".html");
            File.WriteAllText(archivo, html ?? "", System.Text.Encoding.UTF8);
            Aviso?.Invoke("Estructura guardada en " + archivo);
        }

        /// <summary>Borra cookies y sesión, para que el ingreso a ARCA no quede abierto en la máquina.</summary>
        public async Task CerrarSesionAsync()
        {
            var core = Actual?.CoreWebView2;
            if (core != null) await core.Profile.ClearBrowsingDataAsync();
        }
    }
}
