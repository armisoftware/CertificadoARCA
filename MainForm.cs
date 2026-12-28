// Asistente de cinco pasos. Se puede cerrar y retomar: el estado se deduce de los datos guardados
// y de los archivos que ya existen.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CertificadoARCA
{
    public sealed class MainForm : Form
    {
        readonly string archivoEstado = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CertificadoARCA", "datos.json");

        Datos datos = new Datos();
        readonly TabControl pasos = new TabControl { Dock = DockStyle.Fill };
        readonly Label estado = new Label { Dock = DockStyle.Bottom, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };

        TextBox txtRazon, txtCuit, txtAlias, txtCarpeta, txtResultado, txtParametros;
        RadioButton optProduccion, optPrueba;
        Label lblPedido, lblAyuda3;
        Navegador navegador;
        bool sesionLimpia;

        public MainForm()
        {
            Text = "Certificado de facturación electrónica de ARCA";
            ClientSize = new Size(1150, 760);
            MinimumSize = new Size(900, 600);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Controls.Add(pasos);
            Controls.Add(estado);
            CargarEstado();
            pasos.TabPages.Add(PasoDatos());
            pasos.TabPages.Add(PasoPedido());
            pasos.TabPages.Add(PasoArca());
            pasos.TabPages.Add(PasoHabilitar());
            pasos.TabPages.Add(PasoComprobar());
            pasos.SelectedIndexChanged += async (s, e) => await AlCambiarPaso();
            FormClosing += AlCerrar;
            // Al retomar: se elige el paso con la ventana ya creada, para que se active (navegador, comprobación).
            Shown += (s, e) =>
            {
                if (Nucleo.Validar(datos) == null && File.Exists(datos.ArchivoPedido))
                    pasos.SelectedIndex = File.Exists(datos.ArchivoCertificado) ? 4 : 2;
            };
        }

        // ---------------------------------------------------------------- utilidades de armado
        static Label Texto(string t, int ancho = 720) =>
            new Label { Text = t, AutoSize = true, MaximumSize = new Size(ancho, 0), Margin = new Padding(3, 6, 3, 8) };

        static Button Boton(string t, Action accion)
        {
            var b = new Button { Text = t, AutoSize = true, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(3, 4, 8, 4) };
            b.Click += (s, e) => accion();
            return b;
        }

        static FlowLayoutPanel Columna() => new FlowLayoutPanel
        { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(16) };

        static TextBox Campo(FlowLayoutPanel p, string titulo, string valor, int ancho = 420)
        {
            p.Controls.Add(new Label { Text = titulo, AutoSize = true, Margin = new Padding(3, 10, 3, 2) });
            var t = new TextBox { Width = ancho, Text = valor };
            p.Controls.Add(t);
            return t;
        }

        void Error(string mensaje) => MessageBox.Show(this, mensaje, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);

        async Task Intentar(Func<Task> accion)
        {
            try { await accion(); }
            catch (Exception ex) { Error(ex.Message); }
        }

        // ---------------------------------------------------------------- paso 1
        TabPage PasoDatos()
        {
            var pagina = new TabPage("1. Datos");
            var p = Columna();
            p.Controls.Add(Texto("Complete los datos de la empresa que va a facturar. El alias es el nombre con que ARCA va a identificar el certificado."));
            txtRazon = Campo(p, "Razón social (como figura en ARCA)", datos.RazonSocial);
            txtCuit = Campo(p, "CUIT de la empresa", datos.Cuit, 200);
            txtAlias = Campo(p, "Alias del certificado (letras y números, por ejemplo facturacion2026)", datos.Alias, 280);
            p.Controls.Add(new Label { Text = "Ambiente", AutoSize = true, Margin = new Padding(3, 12, 3, 2) });
            optProduccion = new RadioButton { Text = "Producción (facturas reales)", AutoSize = true, Checked = datos.Produccion };
            optPrueba = new RadioButton { Text = "Prueba (homologación)", AutoSize = true, Checked = !datos.Produccion };
            p.Controls.Add(optProduccion);
            p.Controls.Add(optPrueba);
            txtCarpeta = Campo(p, "Carpeta donde guardar los archivos (la carpeta FE_NT del sistema)", datos.Carpeta, 560);
            p.Controls.Add(Boton("Elegir carpeta…", () =>
            {
                using (var d = new FolderBrowserDialog { SelectedPath = txtCarpeta.Text })
                    if (d.ShowDialog(this) == DialogResult.OK) txtCarpeta.Text = d.SelectedPath;
            }));
            p.Controls.Add(Boton("Siguiente", () =>
            {
                LeerPantalla();
                var error = Nucleo.Validar(datos);
                if (error != null) { Error(error); return; }
                GuardarEstado();
                pasos.SelectedIndex = 1;
            }));
            pagina.Controls.Add(p);
            return pagina;
        }

        // ---------------------------------------------------------------- paso 2
        TabPage PasoPedido()
        {
            var pagina = new TabPage("2. Generar el pedido");
            var p = Columna();
            p.Controls.Add(Texto("Se crea la clave privada (.key) y el pedido de certificado (.csr). La clave privada no se envía a nadie: guárdela en un lugar seguro, porque sin ella el certificado no sirve. Si ya existe, se vuelve a usar y no se pisa."));
            p.Controls.Add(Boton("Generar clave y pedido", () =>
            {
                try
                {
                    LeerPantalla();
                    bool nueva = Nucleo.GenerarPedido(datos);
                    GuardarEstado();
                    lblPedido.Text = (nueva ? "Clave nueva creada." : "Se usó la clave que ya existía.") +
                        "\r\nClave: " + datos.ArchivoClave + "\r\nPedido: " + datos.ArchivoPedido;
                }
                catch (Exception ex) { Error(ex.Message); }
            }));
            lblPedido = Texto("");
            p.Controls.Add(lblPedido);
            p.Controls.Add(Boton("Abrir la carpeta", () =>
            {
                LeerPantalla();
                if (Directory.Exists(datos.Carpeta)) Process.Start("explorer.exe", "\"" + datos.Carpeta + "\"");
            }));
            p.Controls.Add(Boton("Siguiente", () => pasos.SelectedIndex = 2));
            pagina.Controls.Add(p);
            return pagina;
        }

        // ---------------------------------------------------------------- paso 3
        TabPage PasoArca()
        {
            var pagina = new TabPage("3. Subir a ARCA");
            var lateral = Columna();
            lateral.Dock = DockStyle.Left;
            lateral.Width = 300;
            lblAyuda3 = Texto("", 250);
            navegador = new Navegador { Dock = DockStyle.Fill };
            navegador.DestinoCertificado = () => { LeerPantalla(); return datos.ArchivoCertificado; };
            navegador.CertificadoDescargado += archivo => AceptarCertificado(archivo, true);
            navegador.Aviso += m => estado.Text = m;

            lateral.Controls.Add(lblAyuda3);
            lateral.Controls.Add(Boton("Cargar el pedido (.csr)", async () => await Intentar(async () =>
            {
                LeerPantalla();
                if (!await navegador.CargarArchivoAsync(datos.ArchivoPedido))
                    Error("En esta pantalla no hay un campo para elegir archivos, o todavía no generó el pedido.\r\nTambién puede elegirlo a mano: " + datos.ArchivoPedido);
                else estado.Text = "Pedido cargado. Continúe con el botón de la página.";
            })));
            lateral.Controls.Add(Boton("Elegir a mano el .crt descargado…", () =>
            {
                using (var d = new OpenFileDialog { Filter = "Certificados|*.crt;*.cer;*.pem|Todos|*.*" })
                    if (d.ShowDialog(this) == DialogResult.OK) { LeerPantalla(); AceptarCertificado(d.FileName, false); }
            }));
            lateral.Controls.Add(Boton("Atrás", () => navegador.Atras()));
            lateral.Controls.Add(Boton("Ir al ingreso de ARCA", () => navegador.Ir(Navegador.UrlLogin)));
            lateral.Controls.Add(Boton("Ir a ver certificado", () => navegador.Ir(Navegador.UrlVerCertificado)));
            lateral.Controls.Add(Boton("Guardar estructura de la página", async () => await Intentar(async () =>
            {
                LeerPantalla();
                await navegador.GuardarEstructuraAsync(Path.Combine(datos.Carpeta, "estructura_paginas"));
            })));
            lateral.Controls.Add(Boton("Siguiente", () => pasos.SelectedIndex = 3));

            pagina.Controls.Add(navegador);
            pagina.Controls.Add(lateral);
            return pagina;
        }

        // ---------------------------------------------------------------- paso 4
        TabPage PasoHabilitar()
        {
            var pagina = new TabPage("4. Habilitar el servicio");
            var p = Columna();
            p.Controls.Add(Texto("Esto se hace en ARCA, en la pestaña «3. Subir a ARCA», con la misma sesión."));
            p.Controls.Add(Texto("A) Asociar el certificado a Facturación Electrónica:\r\n" +
                "  1. Entre a «Administrador de Relaciones de Clave Fiscal» y elija la empresa.\r\n" +
                "  2. «Nueva relación» → Buscar → ARCA → WebServices → «Facturación Electrónica».\r\n" +
                "  3. En Representante, elija el alias del certificado (computador fiscal) y confirme.\r\n" +
                "En el ambiente de prueba se hace en WSASS, con «Crear autorización a servicio», eligiendo wsfe."));
            p.Controls.Add(Texto("B) Dar de alta el punto de venta (solo producción):\r\n" +
                "  1. Servicio «Administración de puntos de venta y domicilios».\r\n" +
                "  2. «A/B/M de puntos de venta» → agregar uno nuevo con sistema «Web Services».\r\n" +
                "  3. Use ese mismo número en el talonario del sistema."));
            p.Controls.Add(Boton("Siguiente", () => pasos.SelectedIndex = 4));
            pagina.Controls.Add(p);
            return pagina;
        }

        // ---------------------------------------------------------------- paso 5
        TabPage PasoComprobar()
        {
            var pagina = new TabPage("5. Comprobar y terminar");
            var p = Columna();
            p.Controls.Add(Texto("Comprueba que el certificado corresponda a la clave y a la CUIT, y muestra qué cargar en los parámetros del sistema."));
            p.Controls.Add(Boton("Comprobar el certificado", () => Comprobar()));
            p.Controls.Add(Boton("Probar la conexión con ARCA", async () => await Intentar(Probar)));
            txtResultado = new TextBox { Multiline = true, ReadOnly = true, Width = 700, Height = 170, ScrollBars = ScrollBars.Vertical };
            p.Controls.Add(txtResultado);
            p.Controls.Add(Texto("Parámetros para cargar en el sistema:"));
            txtParametros = new TextBox { Multiline = true, ReadOnly = true, Width = 700, Height = 90 };
            p.Controls.Add(txtParametros);
            p.Controls.Add(Boton("Copiar", () => { if (txtParametros.TextLength > 0) Clipboard.SetText(txtParametros.Text); }));
            pagina.Controls.Add(p);
            return pagina;
        }

        // ---------------------------------------------------------------- acciones
        async Task AlCambiarPaso()
        {
            LeerPantalla();
            if (pasos.SelectedIndex == 2)
            {
                lblAyuda3.Text = datos.Produccion
                    ? "1. Ingrese con su clave fiscal.\r\n2. Abra «Administración de Certificados Digitales».\r\n3. «Agregar alias»: escriba " + datos.Alias + " y cargue el pedido.\r\n4. Entre al alias con «Ver» y descargue el certificado."
                    : "1. Ingrese con su clave fiscal (de persona física).\r\n2. Abra «WSASS».\r\n3. «Nuevo certificado»: alias " + datos.Alias + " y pegue el contenido del .csr.\r\n4. Copie el certificado que entrega y guárdelo como " + datos.Alias + ".crt.";
                await Intentar(async () => { await navegador.IniciarAsync(); });
            }
            if (pasos.SelectedIndex == 4 && File.Exists(datos.ArchivoCertificado)) Comprobar();
        }

        void AceptarCertificado(string origen, bool descargado)
        {
            try
            {
                var r = Nucleo.Comprobar(origen, datos.ArchivoClave, datos.CuitLimpio);
                if (!r.CorrespondeAClave || !r.CorrespondeACuit)
                {
                    Error("Ese certificado no corresponde a esta clave o a esta CUIT:\r\n" + r.Sujeto);
                    return;
                }
                if (!string.Equals(Path.GetFullPath(origen), Path.GetFullPath(datos.ArchivoCertificado), StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(datos.ArchivoCertificado))
                        File.Copy(datos.ArchivoCertificado, datos.ArchivoCertificado + ".anterior_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                    File.Copy(origen, datos.ArchivoCertificado, true);
                }
                if (descargado) File.Delete(origen);
                estado.Text = "Certificado guardado en " + datos.ArchivoCertificado;
                MessageBox.Show(this, "Certificado correcto y guardado. Siga con el paso 4.", "Listo");
            }
            catch (Exception ex) { Error(ex.Message); }
        }

        bool Comprobar()
        {
            try
            {
                LeerPantalla();
                var r = Nucleo.Comprobar(datos.ArchivoCertificado, datos.ArchivoClave, datos.CuitLimpio);
                txtResultado.Text =
                    "Corresponde a la clave: " + (r.CorrespondeAClave ? "sí" : "NO") + "\r\n" +
                    "Corresponde a la CUIT: " + (r.CorrespondeACuit ? "sí" : "NO") + "\r\n" +
                    "Vigente: " + (r.Vigente ? "sí" : "NO") + "  (desde " + r.Desde.ToString("dd/MM/yyyy") + " hasta " + r.Hasta.ToString("dd/MM/yyyy") + ")\r\n" +
                    "Titular: " + r.Sujeto + "\r\nEmitido por: " + r.Emisor;
                var s = datos.Produccion ? "P" : "H";
                txtParametros.Text = r.Ok
                    ? "FE_CUIT" + s + " = " + datos.CuitLimpio + "\r\n" +
                      "FE_CRT" + s + "  = " + datos.ArchivoCertificado + "\r\n" +
                      "FE_KEY" + s + "  = " + datos.ArchivoClave + "\r\n" +
                      "FE_MODO  = " + (datos.Produccion ? "PROD" : "HOMO")
                    : "";
                return r.Ok;
            }
            catch (Exception ex) { txtResultado.Text = ex.Message; txtParametros.Text = ""; return false; }
        }

        async Task Probar()
        {
            if (!Comprobar()) { Error("Primero hay que tener un certificado correcto."); return; }
            if (datos.Produccion && MessageBox.Show(this,
                    "La prueba pide a ARCA un ticket de acceso real. Mientras ARCA lo considere vigente puede rechazar un nuevo pedido con este mismo certificado, " +
                    "así que conviene probar antes de empezar a facturar con él.\r\n\r\n¿Probar ahora?",
                    "Probar la conexión", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            estado.Text = "Consultando a ARCA…";
            var copia = datos;
            var r = await Task.Run(() => Nucleo.ProbarConexion(copia));
            estado.Text = r.ok ? "Conexión correcta." : "La conexión falló.";
            txtResultado.AppendText("\r\n\r\n" + r.mensaje);
        }

        // ---------------------------------------------------------------- estado
        void LeerPantalla()
        {
            if (txtRazon == null) return;
            datos.RazonSocial = txtRazon.Text.Trim();
            datos.Cuit = txtCuit.Text.Trim();
            datos.Alias = txtAlias.Text.Trim();
            datos.Carpeta = txtCarpeta.Text.Trim();
            datos.Produccion = optProduccion.Checked;
        }

        void CargarEstado()
        {
            try
            {
                if (File.Exists(archivoEstado))
                    datos = new JavaScriptSerializer().Deserialize<Datos>(File.ReadAllText(archivoEstado)) ?? datos;
            }
            catch (Exception) { /* un estado dañado no impide empezar de nuevo */ }
            if (string.IsNullOrEmpty(datos.Carpeta)) datos.Carpeta = Path.Combine(Application.StartupPath, "FE_NT");
        }

        void GuardarEstado()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(archivoEstado));
            File.WriteAllText(archivoEstado, new JavaScriptSerializer().Serialize(datos));
        }

        async void AlCerrar(object sender, FormClosingEventArgs e)
        {
            if (sesionLimpia) return;
            LeerPantalla();
            try { GuardarEstado(); } catch (IOException) { }
            e.Cancel = true;
            sesionLimpia = true;
            try { await navegador.CerrarSesionAsync(); } catch (Exception) { }
            BeginInvoke(new Action(Close));
        }
    }
}
