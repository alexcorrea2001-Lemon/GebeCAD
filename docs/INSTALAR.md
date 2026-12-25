# Instalar GEBECAD Professional

1. En la página de versiones (Releases) de GitHub, descarga **GebeCAD-Setup-x.y.z.exe**.
2. Ábrelo. Windows puede mostrar «Windows protegió su PC» porque el programa no tiene un
   certificado de pago: pulsa **Más información → Ejecutar de todas formas**.
3. Deja marcada la casilla **Crear un icono en el escritorio** y pulsa **Instalar**.

Se instala solo para tu usuario, en `%LocalAppData%\GebeCAD`, sin permisos de administrador.
Si ya tenías una versión anterior descomprimida en esa carpeta, la sustituye.
Para desinstalarlo: **Configuración → Aplicaciones → Aplicaciones instaladas → GEBECAD Professional**.

También existe el `.zip` (GebeCAD-x.y.z-win-x64.zip): es el paquete que usa el botón de actualizar
y sirve para usarlo sin instalar (descomprimir y abrir GebeCAD.exe).

## Actualizar

**Ajustes → Actualizaciones → Buscar actualizaciones.** GEBECAD descarga la nueva versión, comprueba su firma,
la instala y se vuelve a abrir. Es la única vez que el programa usa Internet.

Si el botón no puede, en el mismo sitio está **Descargarla a mano**: baja el instalador y ábrelo. Se pone encima de la
que tienes y no toca tus patrones.

## Volver a la versión anterior

Mantén pulsada la tecla **Mayús** mientras abres GebeCAD.exe.

## Errores

Si algo falla, el registro está en `%LocalAppData%\GebeCAD\logs`.
