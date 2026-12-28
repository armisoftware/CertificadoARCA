using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace CertificadoARCA
{
    static class Program
    {
        // Las bibliotecas viajan dentro del .exe. Se registran antes de que se use cualquiera de ellas.
        static Program()
        {
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                var bytes = Recurso("dll." + new AssemblyName(e.Name).Name);
                return bytes == null ? null : Assembly.Load(bytes);
            };
        }

        static byte[] Recurso(string nombre)
        {
            using (var origen = typeof(Program).Assembly.GetManifestResourceStream(nombre))
            {
                if (origen == null) return null;
                using (var copia = new MemoryStream()) { origen.CopyTo(copia); return copia.ToArray(); }
            }
        }

        /// <summary>
        /// WebView2Loader es código nativo y tiene que estar en disco: se escribe en la carpeta del usuario.
        /// Devuelve esa carpeta.
        /// </summary>
        public static string CarpetaNativa()
        {
            var carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CertificadoARCA", "nativo_" + typeof(Program).Assembly.GetName().Version);
            var archivo = Path.Combine(carpeta, "WebView2Loader.dll");
            var bytes = Recurso("nativa.WebView2Loader.dll");
            Directory.CreateDirectory(carpeta);
            if (!File.Exists(archivo) || new FileInfo(archivo).Length != bytes.Length) File.WriteAllBytes(archivo, bytes);
            return carpeta;
        }

        [STAThread]
        static int Main(string[] args)
        {
            // Uso interno para verificar la generación: CertificadoARCA.exe --generar <carpeta>
            if (args.Length == 2 && args[0] == "--generar")
            {
                Nucleo.GenerarPedido(new Datos
                { RazonSocial = "Empresa de Prueba S.A.", Cuit = "20-11111111-2", Alias = "prueba", Carpeta = args[1] });
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }
}
