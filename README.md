# CertificadoARCA

> **Versión preliminar.** La generación de la clave y del pedido, la firma y la conexión con el servidor de
> prueba están verificadas. La carga automática del `.csr` y la captura del `.crt` en la web de ARCA todavía
> no se probaron con clave fiscal.

Asistente para obtener el certificado de facturación electrónica de ARCA.

## Descargar

**[CertificadoARCA.zip](https://github.com/armisoftware/CertificadoARCA/raw/main/CertificadoARCA.zip)** — descomprimir y ejecutar `CertificadoARCA.exe`; no se instala.
Windows puede avisar que no reconoce el programa porque el ejecutable no está firmado.

## Compilar

    dotnet publish -c Release -o publicar

Para distribuirlo alcanza con `publicar\CertificadoARCA.exe`: las bibliotecas van dentro.

Requiere .NET SDK 8. La aplicación corre sobre .NET Framework 4.8 (32 bits) y WebView2.

## Qué hace

1. Toma razón social, CUIT, alias, ambiente y carpeta.
2. Genera la clave privada (.key) y el pedido (.csr). Nunca pisa una clave existente.
3. Abre la web de ARCA dentro del programa; carga el .csr y captura el .crt descargado.
4. Explica cómo asociar el certificado al servicio y dar de alta el punto de venta.
5. Comprueba el certificado, prueba la conexión y muestra los parámetros FE_* a cargar.

La clave fiscal se ingresa en la página de ARCA: el programa no la lee ni la guarda, y al cerrar
borra la sesión.

No subir al repositorio archivos .key, .crt, .csr ni las páginas guardadas.

## Licencia

MIT. Ver [LICENSE](LICENSE).
