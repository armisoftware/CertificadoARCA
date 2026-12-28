using System;
using System.IO;
using System.Windows.Forms;

namespace CertificadoARCA
{
    static class Program
    {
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
