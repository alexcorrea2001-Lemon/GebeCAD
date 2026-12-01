# Entrega 1 — Diseño

**Fecha:** 2026-12-01 · **Estado:** pendiente de aprobación del usuario
**Referencia:** `docs/GEBECAD_Professional_Documento_Maestro.md`

## 1. Intención

El usuario es patronista profesional, hace patrones desde cero y trabaja
con Gerber AccuMark. Quiere un CAD de patronaje propio, gratuito, offline
y seguro. Esta primera entrega no sirve todavía para hacer un patrón
completo: sirve para **validar la base** (precisión, guardado fiable,
interfaz, ciclo de pruebas y actualización) antes de construir encima.

Claude programa; el usuario decide y prueba en su Windows 11.

## 2. Objetivos

1. Dibujar **puntos** con un clic o escribiendo coordenadas exactas.
2. Unir dos puntos con una **línea** y mostrar su longitud.
3. **Mover** un punto escribiendo la distancia exacta (dx, dy).
4. **Zoom**, desplazamiento y **rejilla** en cm.
5. **Deshacer / rehacer** de todas las operaciones anteriores.
6. **Guardar y abrir** proyectos en formato propio `.gbc`.
7. Botón **«Buscar actualizaciones»** que descarga, verifica e instala
   la nueva versión sin pasar por GitHub.
8. Compilación automática en Windows desde GitHub en cada cambio.

## 3. Fuera de esta entrega

Curvas, piezas, márgenes de costura, piquetes, escalado, marcadas, DXF,
impresión, temas A/B/C y espacios de trabajo. Se diseñarán en entregas
posteriores.

## 4. Antiobjetivos (sería un fracaso aunque «funcione»)

- Perder o corromper un proyecto guardado.
- Errores de medida: una línea de 100 mm debe medir 100 mm.
- Conectarse a Internet sin que el usuario pulse el botón de actualizar.
- Instalar una actualización cuya firma no se haya verificado.
- Necesitar permisos de administrador.

## 5. Restricciones

- Windows 10/11 x64; equipo de pruebas: Windows 11.
- Sin telemetría ni conexiones ocultas.
- Todo el trabajo en la rama `main` (decisión del usuario).
- Sin licencia publicada todavía (todos los derechos reservados).
- Dependencias mínimas y de procedencia conocida.

## 6. Enfoques considerados

| Enfoque | Ventajas | Inconvenientes |
|---|---|---|
| **C# · .NET 10 · WPF** (elegido) | Nativo de Windows, impresión e instalación sencillas, código mantenible | Solo Windows; el dibujo hay que optimizarlo |
| C++ · Qt | Máximo rendimiento, habitual en CAD | Más fallos de memoria; licencia de Qt delicada |
| Rust · egui | Seguridad de memoria, ligero | Interfaz poco madura para paneles e impresión |

Elegido por el usuario (2026-12-01): C# · .NET 10 · WPF, por fiabilidad,
mantenimiento y ser solo para Windows.

## 7. Diseño

### 7.1. Proyectos

```
GebeCAD.sln
src/GebeCAD.Core/      Geometría, modelo, comandos, formato .gbc. Sin WPF.
src/GebeCAD.App/       Interfaz WPF.
src/GebeCAD.Updater/   Pequeño ejecutable que sustituye los archivos.
tests/GebeCAD.Core.Tests/
```

`GebeCAD.Core` no depende de la interfaz y se prueba en Linux y Windows.

### 7.2. Geometría y unidades

- Unidad interna: **milímetros** en `double`. En pantalla: cm con 2
  decimales (configurable más adelante).
- Comparaciones con tolerancia explícita (1e-6 mm), nunca `==`.
- Coordenadas con el eje Y hacia arriba, como en un plano; la conversión
  al eje Y hacia abajo de la pantalla ocurre solo en la interfaz.

### 7.3. Modelo y deshacer

- Documento → lista de puntos (id, x, y, nombre) y líneas (id, punto A,
  punto B). Una línea referencia puntos: si se mueve un punto, la línea
  le sigue.
- Toda modificación pasa por un **comando** reversible (`Do` / `Undo`).
  Pila de deshacer sin límite práctico en esta entrega.
- Borrar un punto usado por una línea borra también la línea, en un solo
  comando deshacible.

### 7.4. Formato `.gbc`

- JSON en UTF-8 con `formatVersion: 1`, unidades y elementos.
- Al abrir: se valida tamaño máximo (50 MB), estructura, números finitos
  y referencias existentes. Un archivo inválido muestra un mensaje claro
  y no abre nada a medias.
- Guardado **atómico**: escribe en un archivo temporal, lo vuelca a disco
  y lo renombra sobre el original, conservando el anterior como `.bak`.

### 7.5. Interfaz

```
┌ Archivo  Editar  Ver  Ayuda ─────────────────────────────┐
│ [Selec.] [Punto] [Línea] [Mover]                         │
├──────────────────────────────────────────┬───────────────┤
│                                          │ Propiedades   │
│        área de dibujo con rejilla        │ X: 12,50 cm   │
│                                          │ Y:  4,00 cm   │
├──────────────────────────────────────────┴───────────────┤
│ X 12,50  Y 4,00 cm · zoom 100 % · Punto: clic o escribe   │
└──────────────────────────────────────────────────────────┘
```

- Rueda: zoom centrado en el cursor. Botón central o espacio + arrastre:
  desplazar.
- Herramienta Punto: clic, o escribir X e Y y pulsar Intro.
- Herramienta Línea: clic en dos puntos existentes (con imán a puntos).
- Herramienta Mover: seleccionar punto, escribir dx y dy.
- Ctrl+Z / Ctrl+Y, Ctrl+S, Ctrl+O, Ctrl+N.
- Aviso al cerrar con cambios sin guardar.

### 7.6. Distribución

- Programa **autocontenido** (incluye .NET; no hay que instalar nada).
- Se instala en `%LocalAppData%\GebeCAD\` → no necesita administrador.
- Primera vez: el usuario descarga el `.zip` de la publicación de GitHub
  y ejecuta `GebeCAD.exe`. Windows SmartScreen avisará porque el
  programa no tiene certificado de firma de código; se acepta con
  «Más información → Ejecutar de todas formas».

### 7.7. Actualización desde la app

1. Menú **Ayuda → Buscar actualizaciones**. Es la única acción que
   conecta a Internet.
2. Consulta la última publicación de
   `github.com/alexcorrea2001-Lemon/GebeCAD` por HTTPS.
3. Si la versión es mayor que la instalada, muestra novedades y pregunta.
4. Descarga el `.zip` y su firma `.sig`.
5. Verifica la firma **ECDSA P-256 / SHA-256** con la clave pública
   incluida en la app (sin bibliotecas externas). Si no coincide, borra la
   descarga y avisa. Nunca instala una versión igual o anterior.
6. Guarda el proyecto abierto (preguntando), cierra la app y lanza
   `GebeCAD.Updater`, que copia la nueva versión en una carpeta nueva,
   cambia a ella y vuelve a abrir GebeCAD.
7. Conserva la versión anterior; si la nueva no arranca, se puede volver.

La clave privada de firma vive solo como secreto de GitHub Actions. El
usuario tendrá que añadir ese secreto una vez en los ajustes del
repositorio (se le darán los pasos).

### 7.8. Compilación (GitHub Actions)

- En cada subida a `main`: compila y pasa las pruebas en Windows.
- Al crear una etiqueta `v0.x.y`: publica el `.zip` firmado como
  publicación de GitHub.

## 8. Pruebas

- Unitarias del núcleo: geometría, comandos y deshacer, lectura/escritura
  `.gbc` (incluidos archivos dañados), comparación de versiones y
  verificación de firmas (válida, alterada, clave incorrecta).
- Manuales del usuario en Windows 11, con una lista de comprobación
  que se entregará con cada versión.

## 9. Decisiones tomadas por Claude (revisables)

- Milímetros internos, cm en pantalla.
- JSON para `.gbc` por ser legible y fácil de validar y migrar.
- ECDSA P-256 en lugar de Ed25519 para no añadir dependencias.
- Distribución portátil en `%LocalAppData%` en lugar de instalador MSI.
- Límite de 50 MB por archivo `.gbc`.

## 10. Lo que se deja al implementador

Nombres de clases, estilo visual concreto de la ventana, colores de la
rejilla y detalles del flujo de GitHub Actions.
