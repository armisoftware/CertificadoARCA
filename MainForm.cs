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
        Label lblPedido, lblAyuda3, lblPaso4;
        Navegador navegador;
        Button btnCargar, btnElegir, btnVer, btnCopiarPedido, btnPegar;
        bool sesionLimpia;

        public MainForm()
        {
            Text = "Certificado de facturación electrónica de ARCA";
            ClientSize = new Size(1000, 640);
            MinimumSize = new Size(640, 420);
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
            Load += (s, e) => AjustarAPantalla();
            // Al retomar: se elige el paso con la ventana ya creada, para que se active (navegador, comprobación).
            Shown += (s, e) =>
            {
                if (Nucleo.Validar(datos) == null && File.Exists(datos.ArchivoPedido))
                    pasos.SelectedIndex = File.Exists(datos.ArchivoCertificado) ? 4 : 2;
            };
        }

        /// <summary>Nunca más grande que el área útil de la pantalla (notebooks, escalas de 125 % o 150 %).</summary>
        void AjustarAPantalla()
        {
            var area = Screen.FromControl(this).WorkingArea;
            if (MinimumSize.Width > area.Width || MinimumSize.Height > area.Height) MinimumSize = Size.Empty;
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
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
            txtRazon = Campo(p, "Razón social (como figura en ARCA)", datos.RazonSocial);
            txtCuit = Campo(p, "CUIT de la empresa", datos.Cuit, 200);
            txtAlias = Campo(p, "Alias del certificado (letras y números, por ejemplo facturacion2026)", datos.Alias, 280);
            p.Controls.Add(new Label { Text = "Ambiente", AutoSize = true, Margin = new Padding(3, 12, 3, 2) });
            optProduccion = new RadioButton { Text = "Producción (facturas reales)", AutoSize = true, Checked = datos.Produccion };
            optPrueba = new RadioButton { Text = "Prueba (homologación)", AutoSize = true, Checked = !datos.Produccion };
            p.Controls.Add(optProduccion);
            p.Controls.Add(optPrueba);
            txtCarpeta = Campo(p, "Carpeta donde guardar (la FE_NT del sistema)", datos.Carpeta, 420);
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
            var ayuda = Columna();
            ayuda.Dock = DockStyle.Right;
            ayuda.Controls.Add(Texto("PARA QUÉ SIRVE ESTE ASISTENTE\r\nPara emitir facturas electrónicas, ARCA exige que el sistema se identifique con un certificado digital. Se obtiene en cinco pasos; puede cerrar el programa y seguir otro día.\r\n\r\nDATOS A COMPLETAR\r\n• Razón social y CUIT: los de la empresa que factura.\r\n• Alias: un nombre que usted elige para reconocer el certificado en ARCA. Use uno distinto en cada renovación y en cada ambiente (por ejemplo facturacion2026 y facturacion2026prueba).\r\n\r\nAMBIENTE: elija bien antes de seguir, porque son certificados distintos y no se pueden intercambiar.\r\n• Producción: facturas reales, con validez fiscal. Es la opción normal. Se tramita en «Administración de Certificados Digitales».\r\n• Prueba (homologación): solo para ensayar; las facturas no tienen validez. Se tramita en otro servicio de ARCA, llamado WSASS.", 330));
            pagina.Resize += (s, e) => ayuda.Width = Math.Max(240, pagina.ClientSize.Width * 2 / 5);
            ayuda.SizeChanged += (s, e) =>
            {
                if (ayuda.Controls.Count > 0) ayuda.Controls[0].MaximumSize = new Size(Math.Max(180, ayuda.ClientSize.Width - 50), 0);
            };
            pagina.Controls.Add(p);
            pagina.Controls.Add(ayuda);
            return pagina;
        }

        // ---------------------------------------------------------------- paso 2
        TabPage PasoPedido()
        {
            var pagina = new TabPage("2. Generar el pedido");
            var p = Columna();
            p.Controls.Add(Texto("En este paso se crean dos archivos en su computadora:\r\n\r\n• Clave privada (.key): es el secreto de la empresa. No se envía a ARCA ni a nadie. Guarde una copia en un lugar seguro: si se pierde, el certificado no sirve y hay que tramitar otro.\r\n• Pedido de certificado (.csr): es lo que se sube a ARCA. No contiene la clave privada.\r\n\r\nApriete «Generar clave y pedido». Si ya hay una clave con ese alias, se vuelve a usar y no se pisa."));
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
            lblAyuda3 = Texto("", 255);
            navegador = new Navegador { Dock = DockStyle.Fill };
            navegador.DestinoCertificado = () => { LeerPantalla(); return datos.ArchivoCertificado; };
            navegador.CertificadoDescargado += archivo => AceptarCertificado(archivo, true);
            navegador.Aviso += m => estado.Text = m;

            lateral.Controls.Add(lblAyuda3);
            lateral.Controls.Add(btnCargar = Boton("Cargar el pedido (.csr)", async () => await Intentar(async () =>
            {
                LeerPantalla();
                if (!await navegador.CargarArchivoAsync(datos.ArchivoPedido))
                    Error("En esta pantalla no hay un campo para elegir archivos, o todavía no generó el pedido.\r\nTambién puede elegirlo a mano: " + datos.ArchivoPedido);
                else estado.Text = "Pedido cargado. Continúe con el botón de la página.";
            })));
            // Homologación (WSASS): el pedido se pega como texto y el certificado se entrega como texto.
            lateral.Controls.Add(btnCopiarPedido = Boton("Copiar el pedido (.csr)", () =>
            {
                LeerPantalla();
                if (!File.Exists(datos.ArchivoPedido)) { Error("Primero genere el pedido (paso 2)."); return; }
                Clipboard.SetText(File.ReadAllText(datos.ArchivoPedido));
                estado.Text = "Pedido copiado. Péguelo en WSASS.";
            }));
            lateral.Controls.Add(btnPegar = Boton("Pegar el certificado copiado", () =>
            {
                LeerPantalla();
                var texto = Clipboard.GetText().Trim();
                if (!texto.StartsWith("-----BEGIN CERTIFICATE-----")) { Error("Primero copie el certificado completo que muestra WSASS, desde la línea BEGIN hasta END."); return; }
                Directory.CreateDirectory(datos.Carpeta);
                var temporal = datos.ArchivoCertificado + ".descarga";
                File.WriteAllText(temporal, texto + "\r\n");
                AceptarCertificado(temporal, true);
            }));
            lateral.Controls.Add(btnElegir = Boton("Elegir a mano el .crt descargado…", () =>
            {
                using (var d = new OpenFileDialog { Filter = "Certificados|*.crt;*.cer;*.pem|Todos|*.*" })
                    if (d.ShowDialog(this) == DialogResult.OK) { LeerPantalla(); AceptarCertificado(d.FileName, false); }
            }));
            lateral.Controls.Add(Boton("Página anterior de ARCA", () => navegador.Atras()));
            lateral.Controls.Add(Boton("Ir al ingreso de ARCA", () => navegador.Ir(Navegador.UrlLogin)));
            lateral.Controls.Add(btnVer = Boton("Ir a ver certificado", () => navegador.Ir(Navegador.UrlVerCertificado)));
            lateral.Controls.Add(Boton("Guardar estructura de la página", async () => await Intentar(async () =>
            {
                LeerPantalla();
                await navegador.GuardarEstructuraAsync(Path.Combine(datos.Carpeta, "estructura_paginas"));
            })));

            // Navegación del asistente, siempre visible al pie de la columna.
            var pie = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false, Padding = new Padding(16, 6, 6, 10) };
            pie.Controls.Add(Boton("Atrás", () => pasos.SelectedIndex = 1));
            pie.Controls.Add(Boton("Siguiente", () => pasos.SelectedIndex = 3));
            var columna = new Panel { Dock = DockStyle.Left, Width = lateral.Width };
            lateral.Dock = DockStyle.Fill;
            columna.Controls.Add(lateral);
            columna.Controls.Add(pie);

            pagina.Controls.Add(navegador);
            pagina.Controls.Add(columna);
            return pagina;
        }

        // ---------------------------------------------------------------- paso 4
        TabPage PasoHabilitar()
        {
            var pagina = new TabPage("4. Habilitar el servicio");
            var p = Columna();
            lblPaso4 = Texto("");
            p.Controls.Add(lblPaso4);
            p.Controls.Add(Boton("Siguiente", () => pasos.SelectedIndex = 4));
            pagina.Controls.Add(p);
            return pagina;
        }

        // ---------------------------------------------------------------- paso 5
        TabPage PasoComprobar()
        {
            var pagina = new TabPage("5. Comprobar y terminar");
            var p = Columna();
            p.Controls.Add(Texto("• «Comprobar el certificado» revisa en su computadora que corresponda a la clave y a la CUIT, y que esté vigente. No se conecta con ARCA.\r\n• «Probar la conexión» pide a ARCA un ticket de acceso, igual que el sistema al facturar. No emite ningún comprobante.\r\n\r\nEs normal que en «Titular» figure su alias y la CUIT (ARCA no incluye la razón social) y en «Emitido por» figure la autoridad de ARCA: «Computadores» en producción y «Computadores Test» en prueba."));
            p.Controls.Add(Boton("Comprobar el certificado", () => Comprobar()));
            p.Controls.Add(Boton("Probar la conexión con ARCA", async () => await Intentar(Probar)));
            txtResultado = new TextBox { Multiline = true, ReadOnly = true, Width = 700, Height = 170, ScrollBars = ScrollBars.Vertical };
            p.Controls.Add(txtResultado);
            p.Controls.Add(Texto("Último paso: cargue estos valores en el sistema, en la ventana de Parámetros, sección Ventas > Fe Afip. El asistente no modifica el sistema."));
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
                btnCargar.Visible = btnVer.Visible = datos.Produccion;
                btnCopiarPedido.Visible = btnPegar.Visible = !datos.Produccion;
                lblAyuda3.Text = string.Format(datos.Produccion
                    ? "AMBIENTE: PRODUCCIÓN\r\n\r\nLa clave fiscal se escribe en la página de ARCA; este programa no la lee ni la guarda.\r\n\r\n1. Ingrese con su clave fiscal.\r\n2. Abra «Administración de Certificados Digitales» y elija la empresa.\r\n3. «Agregar alias»: en el nombre escriba {0}. Use «Cargar el pedido (.csr)» y confirme.\r\n4. En ese alias apriete «Ver» y descargue el certificado. El programa lo guarda y lo comprueba solo.\r\n\r\nSi algo no se carga o no se descarga solo, hágalo con la página y use «Elegir a mano».\r\n\r\n«Guardar estructura» sirve para reportar un problema: guarda el dibujo de la pantalla, sin claves. Puede incluir su CUIT y razón social."
                    : "AMBIENTE: PRUEBA\r\n\r\nNO use «Administración de Certificados Digitales»: ese es el de producción.\r\n\r\n1. Ingrese con su clave fiscal de persona física.\r\n2. Abra «WSASS». Si no aparece, adhiéralo antes desde «Administrador de Relaciones».\r\n3. «Nuevo certificado»: en el nombre escriba {0}. Apriete «Copiar el pedido» y péguelo en la página.\r\n4. WSASS muestra el certificado como texto: cópielo entero, desde BEGIN hasta END, y apriete «Pegar el certificado copiado».\r\n\r\nLa clave fiscal se escribe en la página de ARCA; este programa no la lee ni la guarda.", datos.Alias);
                await Intentar(async () => { await navegador.IniciarAsync(); });
            }
            if (pasos.SelectedIndex == 3)
                lblPaso4.Text = string.Format(datos.Produccion
                    ? "AUTORIZAR EL CERTIFICADO PARA FACTURAR\r\nTener el certificado no alcanza: hay que decirle a ARCA que ese alias puede usar Facturación Electrónica. Se hace en la pestaña «3. Subir a ARCA», con la misma sesión.\r\n\r\nA) Asociar el alias al servicio\r\n  1. Entre a «Administrador de Relaciones de Clave Fiscal» y elija la empresa.\r\n  2. «Nueva relación» → «Buscar» → ARCA → WebServices → «Facturación Electrónica».\r\n  3. En «Representante» busque y elija el alias {0} (computador fiscal) y confirme.\r\n\r\nB) Dar de alta el punto de venta\r\n  1. Abra «Administración de puntos de venta y domicilios».\r\n  2. «A/B/M de puntos de venta» → agregue uno con sistema «Web Services». No sirve el de Comprobantes en línea.\r\n  3. Use ese mismo número en el talonario del sistema.\r\n\r\nARCA puede tardar unos minutos en tomar los cambios."
                    : "AUTORIZAR EL CERTIFICADO DE PRUEBA\r\nSe hace en WSASS, en la pestaña «3. Subir a ARCA».\r\n\r\n  1. «Crear autorización a servicio».\r\n  2. Elija el certificado {0}.\r\n  3. Como CUIT representada ponga la de la empresa, y como servicio «wsfe - Facturación Electrónica».\r\n\r\nEn prueba no hace falta dar de alta el punto de venta en la web.", datos.Alias);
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
                if (r.DeProduccion != datos.Produccion)
                {
                    var del = r.DeProduccion ? "PRODUCCIÓN" : "PRUEBA";
                    var elegido = datos.Produccion ? "PRODUCCIÓN" : "PRUEBA";
                    if (MessageBox.Show(this, "Este certificado es de " + del + " y usted eligió " + elegido + ".\r\n" +
                            "Producción se obtiene en «Administración de Certificados Digitales»; prueba, en WSASS.\r\n\r\n" +
                            "¿Guardarlo igual y pasar a " + del + "?", "Ambiente distinto",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    UsarAmbiente(r.DeProduccion);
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
                if (r.DeProduccion != datos.Produccion)
                {
                    txtResultado.AppendText("\r\n\r\nEste certificado es de " + (r.DeProduccion ? "PRODUCCIÓN" : "PRUEBA") +
                        " y en el paso 1 está elegido " + (datos.Produccion ? "PRODUCCIÓN" : "PRUEBA") + ". No sirve para ese ambiente.");
                    txtParametros.Text = "";
                    return false;
                }
                var s = datos.Produccion ? "P" : "H";
                txtParametros.Text = r.Ok
                    ? "FE_CUIT" + s + " = " + datos.CuitLimpio + "\r\n" +
                      "FE_CRT" + s + "  = " + datos.ArchivoCertificado + "\r\n" +
                      "FE_KEY" + s + "  = " + datos.ArchivoClave + "\r\n" +
                      "FE_MODO  = " + (datos.Produccion ? "PROD" : "TEST")
                    : "";
                return r.Ok;
            }
            catch (Exception ex) { txtResultado.Text = ex.Message; txtParametros.Text = ""; return false; }
        }

        void UsarAmbiente(bool produccion)
        {
            optProduccion.Checked = produccion;
            optPrueba.Checked = !produccion;
            datos.Produccion = produccion;
            GuardarEstado();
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
