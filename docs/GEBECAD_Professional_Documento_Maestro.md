# GEBECAD Professional

## Documento maestro de especificaciones --- borrador inicial

> **Estado:** documento vivo en fase de definición.\
> **Nombre provisional del producto:** GEBECAD Professional.\
> **Plataforma objetivo:** aplicación de escritorio para Windows.\
> **Idioma inicial del documento:** español.\
> **Importante:** este documento recoge las decisiones confirmadas hasta
> ahora y señala expresamente lo que todavía está pendiente de definir.
> No debe interpretarse como una especificación técnica cerrada.

------------------------------------------------------------------------

# 0. Pilares fundamentales del proyecto

Estos principios son la base de GEBECAD Professional. Todas las
decisiones de arquitectura, programación, diseño, distribución y futuras
funcionalidades deberán respetarlos.

## 0.1. Filosofía y finalidad

GEBECAD Professional será un proyecto desarrollado **sin ánimo de
lucro**, orientado a ofrecer herramientas profesionales para patronaje,
escalado, marcadas y otros procesos de la industria textil.

El proyecto estará alojado en un repositorio público de GitHub. El
código fuente y las versiones oficiales se ofrecerán gratuitamente, de
acuerdo con las condiciones de la licencia que finalmente se adopte.

El objetivo es crear una aplicación de escritorio profesional,
construida desde cero, tomando como referencia funcional el sector de
los programas CAD textiles y, en particular, las capacidades de Gerber
AccuMark, sin copiar código, recursos protegidos ni elementos
propietarios.

## 0.2. Seguridad como prioridad

La seguridad es uno de los pilares principales del proyecto.

Requisitos:

-   No incluir virus, malware, spyware, puertas traseras ni componentes
    maliciosos.
-   No realizar conexiones de red ocultas ni transmitir datos del
    usuario.
-   No recopilar telemetría ni información personal de forma silenciosa.
-   Funcionar sin conexión a Internet para las tareas normales de la
    aplicación.
-   No depender de servidores externos para abrir, editar, guardar o
    imprimir proyectos.
-   Validar los archivos importados antes de procesarlos.
-   Evitar la ejecución de código arbitrario procedente de archivos de
    proyecto, plugins o documentos.
-   Utilizar dependencias de procedencia conocida, mantener un
    inventario de ellas y revisar sus vulnerabilidades y licencias.
-   Proteger los proyectos y la configuración frente a daños
    accidentales.
-   Publicar instrucciones para informar de vulnerabilidades de
    seguridad.
-   Revisar y auditar el código siempre que sea posible.

La aplicación deberá aplicar el principio de mínimo privilegio: no
solicitar permisos de administrador salvo que una operación concreta y
justificada lo requiera.

**Criterio de aceptación:** no se considerará suficiente afirmar que el
programa es seguro. Se deberán documentar las medidas adoptadas y
realizar pruebas de seguridad, análisis de dependencias y revisión de
código.

## 0.3. Fiabilidad y estabilidad

La aplicación deberá ser robusta y predecible.

Requisitos:

-   Evitar errores en cálculos geométricos, medidas, escalados y
    marcadas.
-   Evitar la pérdida de proyectos y modificaciones.
-   Incorporar guardado automático configurable.
-   Permitir recuperar el trabajo después de un cierre inesperado.
-   Validar datos y operaciones antes de aplicarlos.
-   Gestionar los errores sin cerrar toda la aplicación cuando sea
    posible.
-   Mantener la integridad de las piezas, curvas, puntos, tallas y demás
    datos.
-   Incorporar pruebas unitarias, de integración, regresión y
    aceptación.
-   Proporcionar mensajes de error comprensibles y registros técnicos
    útiles.
-   Permitir deshacer y rehacer operaciones cuando corresponda.

No se prometerá una aplicación matemáticamente libre de cualquier error
imaginable. El objetivo será prevenir, detectar, reproducir y corregir
los errores mediante controles y pruebas rigurosas.

## 0.4. Rendimiento y bajo consumo de recursos

GEBECAD deberá ser rápido y eficiente, incluidos los ordenadores
modestos compatibles.

Requisitos:

-   Minimizar el consumo de memoria RAM.
-   Evitar el uso innecesario de CPU y GPU.
-   No mantener procesos residentes innecesarios.
-   Evitar servicios en segundo plano que no sean imprescindibles.
-   Optimizar el motor geométrico y el renderizado del espacio CAD.
-   Permitir trabajar con proyectos grandes sin ralentizaciones
    excesivas.
-   Evitar fugas de memoria y acumulación de recursos.
-   Cargar bajo demanda los módulos y recursos que no se estén
    utilizando.
-   Medir el rendimiento con proyectos de prueba representativos.

Los objetivos cuantitativos de memoria, tiempo de apertura, respuesta de
herramientas y tamaño de instalación se definirán cuando se conozcan los
ordenadores de referencia y el tamaño esperado de los proyectos.

## 0.5. Calidad del código y mantenimiento

-   Código modular, legible y mantenible.
-   Arquitectura preparada para crecer sin convertir el programa en un
    bloque monolítico.
-   Documentación técnica actualizada.
-   Control de versiones mediante Git.
-   Revisiones de cambios antes de incorporarlos a la rama principal.
-   Pruebas automatizadas en integración continua.
-   Gestión coherente de errores y excepciones.
-   Registro de cambios por versión.
-   Separación entre interfaz, lógica de negocio, motor geométrico,
    almacenamiento e importadores/exportadores.

La cantidad de funcionalidades nunca deberá prevalecer sobre la
seguridad, la estabilidad y la precisión.

## 0.6. Licencia y distribución: uso no comercial

La intención del proyecto es permitir que cualquier persona pueda
obtener, estudiar, utilizar, modificar y compartir GEBECAD
gratuitamente, pero impedir que terceros vendan el programa o
comercialicen copias y versiones derivadas sin autorización.

La licencia deberá contemplar expresamente:

### Usos que se quieren permitir

-   Descargar el programa gratuitamente.
-   Utilizarlo sin pagar licencias.
-   Utilizarlo en casa, centros educativos, talleres y empresas.
-   Utilizarlo profesionalmente para diseñar patrones y fabricar prendas
    que después se vendan.
-   Consultar el código fuente.
-   Modificar el código para uso personal o interno.
-   Crear versiones modificadas.
-   Compartir gratuitamente copias y modificaciones, conservando los
    avisos y condiciones exigidos por la licencia.
-   Contribuir al desarrollo del proyecto.

### Usos que se quieren prohibir sin autorización expresa

-   Vender GEBECAD.
-   Cobrar por licencias de uso del programa.
-   Vender copias del programa.
-   Comercializar versiones modificadas o derivadas.
-   Cobrar suscripciones por acceder a las funciones de GEBECAD.
-   Incluir el programa en un paquete comercial de pago cuando ello
    implique comercializar el propio software.
-   Utilizar la marca GEBECAD para presentar una versión modificada como
    oficial.

### Decisión sobre la licencia

La licencia MIT **no cumple** el objetivo porque permite el uso
comercial.

Se estudiará una licencia específica de uso no comercial para el código
fuente, redactada de forma clara y revisada jurídicamente antes de
publicarse. Una licencia con restricciones no comerciales no se
considera normalmente una licencia Open Source según la definición de la
Open Source Initiative; por tanto, el proyecto deberá describirse con
precisión como código fuente público o *source-available*, y no afirmar
que tiene una licencia OSI aprobada.

La licencia deberá resolver, como mínimo:

-   Qué se entiende por vender o comercializar el programa.
-   La diferencia entre vender el software y utilizarlo en una empresa
    para fabricar y vender productos textiles.
-   La redistribución gratuita de copias.
-   Las versiones modificadas y derivadas.
-   Los servicios de instalación, formación, soporte o consultoría.
-   Las contribuciones de terceros y los derechos sobre ellas.
-   La titularidad de los derechos de autor y el procedimiento para
    autorizar excepciones.

**Decisión ya confirmada:** una empresa podrá utilizar GEBECAD
gratuitamente en su actividad profesional y vender las prendas
fabricadas con él. Lo que se pretende impedir es que cobre por el propio
software o sus versiones derivadas.

La licencia definitiva y la titularidad de los derechos deberán
revisarse jurídicamente. No se publicará una licencia improvisada ni se
atribuirá al proyecto una garantía legal que no haya sido verificada.

## 0.7. Principio rector

**La seguridad, la fiabilidad, la precisión y el rendimiento están por
encima de cualquier funcionalidad adicional.**

Si una característica compromete estos principios, deberá rediseñarse,
aislarse o descartarse.

GEBECAD crecerá progresivamente, con pruebas y documentación, sin
sacrificar la integridad del trabajo del usuario.

## 0.8. Pilar fundamental: que funcione, que se entienda y que vaya fluido

Decisión del usuario (D-026, 2026-12-02). Es uno de los pilares
fundamentales de la aplicación y se aplica a todo lo que se construya,
y también a revisar lo ya construido.

### 0.8.1. Lo que haces, funciona

-   Cada herramienta hace exactamente lo que su nombre y su ayuda dicen.
-   Toda operación se puede deshacer y rehacer.
-   Si algo no se puede hacer, la aplicación lo dice en lenguaje claro y
    explica por qué y qué hacer; nunca falla en silencio ni deja el
    patrón a medias.
-   Ninguna herramienta se da por terminada hasta probarla en la ventana
    real (prueba de humo con captura revisada) además de sus pruebas
    automáticas.

### 0.8.2. Fácil y cómoda sin haber usado nunca un CAD

-   Cada herramienta muestra en todo momento qué paso toca ahora y qué
    hace cada botón del ratón («Elige la línea · Clic derecho:
    confirmar · Esc: cancelar»).
-   Nombres claros en español, sin siglas ni jerga innecesaria.
-   Un buscador de comandos permite encontrar cualquier herramienta
    escribiendo lo que se quiere hacer.
-   Lo que se ve en pantalla es lo que va a pasar: vista previa antes de
    confirmar.
-   Los valores por defecto son los razonables para el trabajo habitual.

### 0.8.3. Con soltura para quien tiene experiencia

-   Atajos de teclado, barra rápida personalizable y entrada de valores
    exactos junto al cursor.
-   Sin asistentes obligatorios, confirmaciones de más ni avisos que
    estorben: la ayuda está ahí, pero no ata («sin soga al cuello»).
-   Las preferencias del usuario se recuerdan.

### 0.8.4. Fluida y ligera

-   Sin retrasos perceptibles al mover piezas, hacer zoom o arrastrar.
-   Bajo consumo de memoria y procesador; nada trabajando en segundo
    plano sin motivo; no repintar ni recalcular de más.
-   El rendimiento se mide con proyectos grandes en las pruebas
    automáticas, y el usuario confirma la sensación en su equipo.

**Criterio de aceptación:** una herramienta o pantalla no se considera
terminada si un usuario sin experiencia no sabe qué hacer a
continuación, si un usuario experto necesita pasos innecesarios, o si
produce retrasos visibles.

------------------------------------------------------------------------

# 1. Visión general del producto

## 1.1. Nombre

**GEBECAD Professional** es el nombre provisional acordado para el
proyecto.

Antes de su publicación o comercialización de servicios asociados se
comprobará la disponibilidad del nombre y de la marca en los registros
pertinentes, así como de los dominios y nombres de usuario que se
quieran utilizar.

## 1.2. Tipo de aplicación

-   Aplicación de escritorio instalada en el ordenador.
-   Diseñada para Windows.
-   No será una aplicación web.
-   Funcionamiento completamente offline.
-   Los proyectos y datos se almacenarán localmente, salvo que en el
    futuro se apruebe expresamente alguna función opcional de conexión.

## 1.3. Sistemas operativos

Objetivo inicial:

-   Windows 10.
-   Windows 11.
-   Futuras versiones de Windows, siempre que sean técnicamente
    compatibles.

La compatibilidad con cada versión deberá comprobarse mediante pruebas.
No se asumirá que una versión futura funcionará automáticamente sin
validación.

## 1.4. Usuarios previstos

La aplicación se orientará a todos los niveles:

-   Personas que están aprendiendo patronaje.
-   Patronistas profesionales.
-   Talleres de confección.
-   Empresas textiles.
-   Departamentos de diseño y desarrollo de producto.
-   Equipos de patronaje y producción.

La interfaz deberá poder adaptarse al nivel y a las necesidades de cada
usuario.

## 1.5. Referencia funcional

Gerber AccuMark se utilizará como referencia para estudiar flujos de
trabajo y capacidades habituales de CAD textil.

GEBECAD deberá tener implementación, código, diseño técnico y recursos
propios. No se copiará código propietario, documentación protegida,
interfaces exactas, iconos, marcas ni otros activos protegidos de
terceros.

------------------------------------------------------------------------

# 2. Alcance funcional previsto

El objetivo es que la aplicación pueda crecer hasta cubrir un flujo
profesional de patronaje y producción textil.

Los siguientes módulos se consideran parte del alcance que se debe
estudiar y especificar. Su presencia en esta lista no significa que
estén ya implementados ni que todos deban estar activos en la primera
versión.

## 2.1. Módulos previstos

1.  Patronaje CAD 2D.
2.  Dibujo y construcción geométrica.
3.  Edición de piezas, líneas, curvas y puntos.
4.  Transformación de patrones.
5.  Escalado industrial.
6.  Tablas de medidas.
7.  Reglas de patronaje.
8.  Marcadas manuales.
9.  Marcadas automáticas y optimización. Estaban fuera por la decisión
    D-021; el usuario las pidió el 2026-12-23 y están en la 0.44.
10. Cálculo de consumo de tejido.
11. Gestión de modelos, piezas y colecciones.
12. Digitalización de patrones físicos.
13. Importación y exportación de archivos.
14. Impresión y ploteado.
15. Fichas técnicas y documentación de producción.
16. Gestión de proyectos.
17. Biblioteca de materiales y tejidos.
18. Herramientas de validación y control de calidad.
19. Automatización y scripts, sujetos a un diseño de seguridad estricto.
20. ~~Visualización 3D~~. **Fuera del alcance** por decisión D-021.

## 2.2. Activación de funciones desde Ajustes

El usuario ha solicitado que las funcionalidades no seleccionadas
inicialmente también se contemplen en el proyecto y que puedan
habilitarse desde Ajustes.

Por tanto:

-   La arquitectura deberá permitir módulos opcionales.
-   Los módulos podrán habilitarse o deshabilitarse desde Ajustes cuando
    corresponda.
-   La interfaz no deberá mostrar herramientas desactivadas como si
    estuvieran disponibles.
-   Las dependencias entre módulos deberán comprobarse.
-   Desactivar un módulo no podrá borrar ni dañar los datos creados con
    él.
-   Los módulos opcionales no deberán consumir recursos innecesarios
    cuando estén desactivados.

Se deberá distinguir entre módulos incluidos en la instalación, módulos
opcionales distribuidos con el programa y futuras extensiones. Dado el
requisito offline, no se dependerá de una tienda o servidor para activar
funciones esenciales.

## 2.3. Objetivo de paridad funcional con Gerber AccuMark

Decisión del usuario (2 de diciembre de 2026): GEBECAD debe hacer todo lo
que hace AccuMark en el trabajo de patronaje, con un manejo más sencillo y
un acabado mejor. Esto se entiende como paridad de funciones, no de
interfaz: no se copian pantallas, iconos, nombres ni código de AccuMark.

Las exclusiones de D-021 siguen vigentes: 3D y lectura de archivos
nativos de AccuMark. La marcada automática dejó de estar excluida el
2026-12-23, por decisión del usuario.

Inventario de lo que se ve en los vídeos de referencia (27 vídeos,
unas 6 h 20 min, revisados por muestreo) y en qué versión entra:

| Área | Qué hace AccuMark | Versión prevista |
|------|-------------------|------------------|
| Dibujo | Punto, punto en línea, intersección, línea, curva, paralela, perpendicular, rectángulo, piquete | Hecho hasta 0.11 |
| Dibujo | Modificar líneas: alargar, acortar, dividir, unir, copiar, reflejar | Hecho en 0.12 (salvo Sujetar, Intercambiar, Reemplazar y Aplanar: D-029) |
| Puntos | Atributos de punto (marca, fuente, atributo) que condicionan costura, escalado y piquetes | 0.13 (inicio) |
| Piezas | Crear trazo con líneas internas, lomo, desdoblar, espejo, unir, cortar pieza | Hecho en 0.13 |
| Piezas | Mover, girar, invertir, colocar y girar, realinear hilo | Hecho en 0.14 |
| Costuras | Margen con tipos (regular o manual), editar posición punto a punto, esquinas | Hecho en 0.15 (margen en un tramo; esquina siempre prolongada: D-033) |
| Piezas | Taladros, anotaciones, piquete en esquina, hilo al bies | Hecho en 0.15 |
| Medidas | Medir longitudes, ángulos, curvas, contornos; círculos y arcos | 0.14 |
| Confección | Pinzas, pliegues, fruncidos, holgura repartida | Hecho en 0.16 (huecos y encontrados sin tejado todavía) |
| Verificación | Recorrer pieza midiendo tramos; comparar contornos que se cosen | 0.17 |
| Escalado | Tabla de reglas en forma de hoja: incrementos X e Y por talla y punto, método de escalado, saltos de tabla | 0.18 |
| Escalado | Tablas de medidas por talla, vista previa de cada talla | 0.18 |
| Modelo | Modelo con piezas, tejidos, cantidades y tallas | 0.19 |
| Orden | Orden de producción: número, ancho y largo de tejido, límites, casados de cuadro o raya, tabla de tallas con cantidad y dirección | 0.19 |
| Área de trabajo | Teclas F2 y F10, enviar pieza al menú | 0.20 |
| Marcada | Separación, bloque sin fin (tubular), ocultar piezas, bordes, código, límites de tendido por categoría, rotaciones y hilo respetado | 0.21 |
| Digitalización | Digitalizar con tableta y con líneas internas | Nueva versión, sin asignar |
| Archivos | Carpetas, categoría y descripción por pieza, búsqueda por descripción | Nueva versión, sin asignar |
| Salida | DXF AAMA/ASTM, impresión y plotter a escala real | 0.22 |
| Costo | Consumo de tejido (módulo 10 de la sección 2.1) | Nueva versión, sin asignar |

Pendiente de decidir con el usuario: cuál de las filas sin versión
entra antes, según lo que usa en su trabajo diario.

------------------------------------------------------------------------

# 3. Diseño visual e interfaz

## 3.1. Tres estilos intercambiables

La aplicación deberá permitir cambiar entre tres estilos visuales:

### Estilo A --- CAD clásico

-   Apariencia técnica y sobria.
-   Tema oscuro o gris.
-   Herramientas visibles y accesibles.
-   Organización inspirada en estaciones CAD tradicionales.

### Estilo B --- Moderno

-   Interfaz limpia y contemporánea.
-   Jerarquía visual clara.
-   Paneles organizados.
-   Uso cómodo en pantallas actuales.

### Estilo C --- Industrial textil

-   Interfaz especializada en patronaje.
-   Herramientas y paneles orientados a flujos de trabajo textiles.
-   Información técnica accesible.
-   Referencia funcional al tipo de entorno de los programas CAD
    textiles profesionales, sin copiar su interfaz o recursos
    protegidos.

El usuario ha elegido inicialmente el estilo C como referencia, pero
quiere poder cambiar entre A, B y C.

El cambio de estilo no deberá alterar los datos, geometría, proyectos ni
configuraciones funcionales.

## 3.2. Espacios de trabajo intercambiables

La aplicación deberá contemplar espacios de trabajo especializados, por
ejemplo:

-   Diseño de patrones.
-   Escalado.
-   Marcadas.
-   Digitalización.
-   Gestión de modelos y producción.

El usuario podrá cambiar de espacio de trabajo según la tarea. La
distribución y las herramientas visibles podrán variar según el espacio
seleccionado.

## 3.3. Organización de ventanas --- pendiente de confirmación

Se propone estudiar:

-   Paneles acoplables.
-   Paneles flotantes.
-   Ventanas independientes.
-   Varias pestañas de proyectos.
-   Varios patrones abiertos simultáneamente.
-   Comparación entre tallas.
-   Pantalla completa.
-   Distribuciones personalizadas guardables.

Estas opciones se han presentado como propuesta, pero todavía no han
sido confirmadas expresamente.

------------------------------------------------------------------------

# 4. Compatibilidad e intercambio de archivos

## 4.1. Formatos solicitados

Los formatos que el usuario quiere contemplar son:

  -----------------------------------------------------------------------
  Formato                             Objetivo
  ----------------------------------- -----------------------------------
  DXF AAMA                            Importación y exportación

  DXF ASTM                            Importación y exportación

  PLT / HPGL                          Importación y exportación, según
                                      las capacidades y el uso del
                                      formato

  PDF                                 Importación y exportación

  SVG                                 Importación y exportación

  Archivos nativos de Gerber AccuMark **Fuera del alcance** (D-021). El
                                      intercambio con AccuMark se hará
                                      mediante DXF AAMA / ASTM

  Formato nativo GEBECAD              Crear un formato propio
  -----------------------------------------------------------------------

La compatibilidad deberá probarse con archivos reales de distintas
procedencias. No se afirmará compatibilidad completa hasta superar
pruebas de importación, exportación y conservación de datos.

## 4.2. Formato nativo

Se deberá diseñar un formato propio capaz de conservar, cuando proceda:

-   Geometría de piezas.
-   Puntos y segmentos.
-   Líneas y curvas.
-   Piquetes.
-   Márgenes y costuras.
-   Líneas internas.
-   Agujeros y marcas.
-   Nombres y referencias de piezas.
-   Tallas y reglas de escalado.
-   Información de modelos.
-   Anotaciones.
-   Datos de marcada.
-   Unidades y escala.
-   Metadatos necesarios para reconstruir el proyecto.

El formato deberá tener versión, validación, documentación y mecanismos
para facilitar futuras migraciones.

## 4.3. Compatibilidad con Gerber AccuMark

> **Actualización 2026-12-01 (D-021):** no se implementará la lectura de
> archivos nativos de AccuMark. La compatibilidad se limitará a los
> formatos de intercambio DXF AAMA / ASTM que AccuMark puede exportar.
> El texto siguiente se conserva como referencia para ese trabajo con DXF.

El usuario desea poder abrir patrones creados en Gerber AccuMark si
resulta posible.

Se deberá:

1.  Investigar los formatos de intercambio documentados y disponibles.
2.  Priorizar formatos públicos y estándares textiles.
3.  Conseguir archivos de prueba legítimos y representativos.
4.  Identificar qué información se conserva y cuál se pierde.
5.  Comprobar las condiciones legales de cada método de
    interoperabilidad.
6.  Implementar importadores y exportadores independientes.
7.  Documentar las limitaciones de compatibilidad.

No se prometerá compatibilidad con formatos propietarios o versiones
concretas hasta haberla probado. No se intentará eludir protecciones
técnicas ni copiar componentes propietarios.

------------------------------------------------------------------------

# 5. Arquitectura técnica --- pendiente de decisión

La tecnología de implementación todavía no se ha elegido.

Antes de seleccionar lenguajes, frameworks o bibliotecas se deberán
comparar alternativas teniendo en cuenta:

-   Compatibilidad con Windows 10 y 11.
-   Rendimiento en proyectos CAD grandes.
-   Consumo de RAM y CPU.
-   Calidad del renderizado 2D.
-   Precisión geométrica.
-   Facilidad para implementar curvas y operaciones vectoriales.
-   Acceso a impresoras y plotters.
-   Importación y exportación de formatos.
-   Mantenibilidad a largo plazo.
-   Licencias de las dependencias.
-   Posibilidad de compilar y distribuir offline.
-   Seguridad de la cadena de suministro.

## 5.1. Separación de componentes

La arquitectura deberá separar, como mínimo:

-   Interfaz gráfica.
-   Motor geométrico.
-   Modelo de datos de patronaje.
-   Motor de escalado.
-   Motor de marcadas.
-   Importadores y exportadores.
-   Almacenamiento y gestión de proyectos.
-   Impresión y ploteado.
-   Preferencias y configuración.
-   Registro de errores y diagnóstico.
-   Sistema de módulos opcionales.

La elección concreta y los límites entre componentes se documentarán
antes de iniciar la implementación principal.

## 5.2. Funcionamiento offline

La aplicación deberá poder instalarse, abrirse, utilizarse, guardar
proyectos, importar y exportar archivos y trabajar con sus funciones
principales sin conexión a Internet.

Las actualizaciones no serán necesarias para el funcionamiento cotidiano.

**Actualización 2026-12-01 (D-024):** la aplicación incluirá un botón
«Buscar actualizaciones» que descarga e instala la nueva versión desde
las publicaciones oficiales del repositorio de GitHub, sin que el
usuario tenga que ir a GitHub. Reglas:

-   Solo se conecta a Internet cuando el usuario pulsa el botón.
-   Antes de instalar, comprueba la firma digital del paquete con una
    clave pública incluida en la aplicación; si la firma no es válida,
    no instala nada.
-   Pide confirmación y guarda el trabajo abierto antes de actualizar.
-   Conserva la versión anterior para poder volver a ella.

No se implementarán actualizaciones silenciosas ni comunicaciones
ocultas.

------------------------------------------------------------------------

# 6. Seguridad de archivos y proyectos

El tratamiento de archivos es una superficie importante de riesgo.

Requisitos previstos:

-   Validar estructura, tamaño y contenido de los archivos.
-   Limitar el consumo de recursos al procesar archivos malformados.
-   Evitar rutas de archivo manipuladas y accesos fuera de las carpetas
    autorizadas.
-   Evitar sobrescribir archivos sin confirmación cuando exista riesgo
    de pérdida.
-   Guardar mediante operaciones resistentes a interrupciones.
-   Mantener copias de recuperación configurables.
-   No ejecutar macros, scripts o contenido activo de archivos
    importados de forma automática.
-   Tratar los archivos de terceros como datos no confiables.
-   Documentar el formato nativo y sus reglas de validación.

------------------------------------------------------------------------

# 7. Guardado, recuperación y copias de seguridad

Se deberán especificar e implementar:

-   Guardado manual.
-   Guardado automático configurable.
-   Recuperación después de cierres inesperados.
-   Historial de versiones o puntos de restauración.
-   Copias de seguridad locales.
-   Detección de proyectos dañados.
-   Exportación de copias de seguridad.
-   Confirmación antes de operaciones destructivas.

Los mecanismos de recuperación deberán probarse con cierres forzados,
falta de espacio y errores de escritura.

------------------------------------------------------------------------

# 8. Rendimiento y pruebas

Se crearán proyectos de prueba de distintos tamaños y complejidades.

Las pruebas deberán medir:

-   Tiempo de inicio.
-   Tiempo de apertura y guardado.
-   Tiempo de respuesta al mover y editar piezas.
-   Tiempo de cálculo de escalados.
-   Tiempo de generación de marcadas.
-   Memoria RAM utilizada.
-   Uso de CPU y GPU.
-   Comportamiento con proyectos grandes.
-   Estabilidad en sesiones prolongadas.

Los objetivos numéricos se establecerán después de definir el hardware
mínimo y los casos de uso representativos.

------------------------------------------------------------------------

# 9. GitHub, documentación y distribución

El proyecto estará alojado en GitHub.

Se prevén, como mínimo, los siguientes elementos:

-   `README.md`: presentación, objetivos e instrucciones.
-   `LICENSE`: licencia definitiva.
-   `SECURITY.md`: comunicación responsable de vulnerabilidades.
-   `CONTRIBUTING.md`: normas para contribuir.
-   `CHANGELOG.md`: historial de versiones.
-   Documentación de instalación y compilación.
-   Documentación de arquitectura.
-   Pruebas automatizadas.
-   Inventario de dependencias y licencias.
-   Instrucciones para generar instaladores de Windows.

Las versiones oficiales deberán identificarse claramente. Se estudiará
la firma digital de instaladores y actualizaciones para que el usuario
pueda comprobar su procedencia e integridad.

------------------------------------------------------------------------

# 10. Plan de desarrollo propuesto

El desarrollo deberá realizarse por fases, evitando intentar construir
todas las funciones a la vez.

## Fase 1 --- Definición y diseño

-   Completar las preguntas funcionales.
-   Definir los flujos de trabajo.
-   Diseñar la interfaz.
-   Elegir tecnologías.
-   Definir el modelo de datos.
-   Establecer los requisitos mínimos de hardware.
-   Definir la licencia con revisión jurídica.

## Fase 2 --- Base de la aplicación

-   Instalador para Windows.
-   Ventana principal.
-   Preferencias y ajustes.
-   Sistema de proyectos.
-   Guardado y recuperación.
-   Espacio de trabajo CAD inicial.

## Fase 3 --- Motor de patronaje 2D

-   Geometría básica.
-   Puntos, líneas y curvas.
-   Selección y edición.
-   Construcción de piezas.
-   Operaciones de patronaje.
-   Anotaciones y marcas.

## Fase 4 --- Escalado y medidas

-   Tablas de medidas.
-   Reglas de escalado.
-   Graduación de piezas.
-   Validación de resultados.

## Fase 5 --- Marcadas

-   Colocación manual.
-   Restricciones de tejido.
-   Cálculo de consumo.
-   Optimización progresiva.

## Fase 6 --- Intercambio de archivos

-   DXF AAMA.
-   DXF ASTM.
-   PLT / HPGL.
-   PDF.
-   SVG.
-   Investigación e interoperabilidad con Gerber AccuMark.
-   Formato nativo completo.

## Fase 7 --- Producción y módulos adicionales

-   Gestión de modelos.
-   Fichas técnicas.
-   Digitalización.
-   Impresión y ploteado.
-   Funciones opcionales priorizadas.

## Fase 8 --- Estabilización y publicación

-   Pruebas funcionales.
-   Pruebas de rendimiento.
-   Auditoría de seguridad.
-   Corrección de errores.
-   Documentación.
-   Instalador.
-   Publicación en GitHub.

Este plan es preliminar. El orden definitivo dependerá de las respuestas
pendientes y de las dependencias técnicas.

------------------------------------------------------------------------

# 11. Decisiones confirmadas

  -----------------------------------------------------------------------
  ID                      Decisión                Estado
  ----------------------- ----------------------- -----------------------
  D-001                   Nombre provisional:     Confirmada
                          GEBECAD Professional    provisionalmente

  D-002                   Proyecto sin ánimo de   Confirmada
                          lucro                   

  D-003                   Repositorio público en  Confirmada
                          GitHub                  

  D-004                   Distribución gratuita   Confirmada

  D-005                   Permitir uso            Confirmada
                          profesional gratuito,   
                          también en empresas     

  D-006                   Impedir la venta del    Confirmada como
                          programa y versiones    objetivo de licencia
                          derivadas sin           
                          autorización            

  D-007                   Aplicación de           Confirmada
                          escritorio instalada en 
                          Windows                 

  D-008                   Funcionamiento          Confirmada
                          completamente offline   

  D-009                   Objetivo Windows 10, 11 Confirmada
                          y futuras versiones     
                          compatibles             

  D-010                   Referencia funcional:   Confirmada
                          Gerber AccuMark         

  D-011                   Estilo visual C como    Confirmada
                          referencia inicial      

  D-012                   Posibilidad de cambiar  Confirmada
                          entre estilos A, B y C  

  D-013                   Espacios de trabajo     Confirmada
                          intercambiables         

  D-014                   Funcionalidades         Confirmada como
                          adicionales             objetivo
                          contempladas y          
                          configurables desde     
                          Ajustes                 

  D-015                   DXF AAMA y ASTM         Solicitados

  D-016                   PLT / HPGL, PDF y SVG   Solicitados

  D-017                   Investigar              **Sustituida por
                          compatibilidad con      D-021** (2026-12-01)
                          archivos Gerber         
                          AccuMark                

  D-018                   Crear formato nativo    Propuesto para el
                          propio                  proyecto

  D-019                   Seguridad, fiabilidad y Confirmada
                          bajo consumo como       
                          prioridades             

  D-020                   No utilizar licencia    Confirmada
                          MIT, porque no          
                          satisface la            
                          restricción comercial   

  D-021                   Fuera del alcance:      Confirmada
                          marcada automática      (2026-12-01)
                          competitiva, 3D y       
                          archivos nativos de     
                          AccuMark                

  D-022                   Desarrollo: lo          Confirmada
                          programa Claude; el     (2026-12-01)
                          usuario, patronista     
                          con experiencia en      
                          AccuMark, decide y      
                          prueba                  

  D-023                   Tecnología: C# con .NET Confirmada
                          10 y WPF; equipo de     (2026-12-01)
                          pruebas en Windows 11;  
                          todo el trabajo en la   
                          rama `main`             

  D-024                   Botón de actualización  Confirmada
                          dentro de la app, con   (2026-12-01)
                          firma verificada (ver   
                          5.2)                    

  D-025                   Licencia: de momento    Confirmada
                          ninguna (todos los      (2026-12-01)
                          derechos reservados)    
                          hasta tener la          
                          definitiva              

  D-026                   Pilar fundamental:      Confirmada
                          que funcione, fácil     (2026-12-02)
                          para quien empieza,     
                          sin atar a quien sabe,  
                          fluida y ligera (ver    
                          0.8)                    

  D-027                   Unidad de trabajo:      Confirmada
                          siempre centímetros;    (2026-12-02)
                          no se añaden pulgadas   
                          ni fracciones           

  D-028                   Líneas mixtas: cada     Confirmada
                          punto intermedio es     (2026-12-03)
                          esquina o curva;        
                          formato .gbc v6 (los    
                          v1 a v5 se siguen       
                          abriendo)               

  D-030                   Reparto de piezas:      Confirmada
                          0.13 construir, 0.14    (2026-12-03)
                          colocar, 0.15 acabado   

  D-031                   Pieza en lomo: sale     Confirmada
                          entera e independiente  (2026-12-03)
                          (no enlazada)           

  D-032                   Al colocar una pieza    Confirmada
                          que comparte trazo, se  (2026-12-03)
                          separa sola (opción a)  

  D-033                   Esquina del margen:     Confirmada
                          siempre prolongada (no  (2026-12-03)
                          hay selector de tipo);  
                          0.15 acabado, pinzas a  
                          0.16                    

  D-029                   Sujetar, Intercambiar,  Pendiente de
                          Reemplazar y Aplanar    explicación del
                          quedan fuera hasta      usuario
                          saber qué hacen         
  -----------------------------------------------------------------------

------------------------------------------------------------------------

# 12. Preguntas pendientes de definición

No se deben inventar respuestas a estas preguntas. Se irán resolviendo
con el usuario y se actualizará este documento.

## 12.1. Tipos de prendas

**Pregunta 12:** ¿Qué prendas deberá permitir realizar?

Opciones que se deben valorar:

-   Hombre.
-   Mujer.
-   Niño y bebé.
-   Camisería.
-   Pantalones.
-   Chaquetas y abrigos.
-   Vestidos y faldas.
-   Ropa deportiva.
-   Lencería.
-   Ropa laboral.
-   Ropa interior.
-   Baño.
-   Calzado.
-   Tapicería y hogar.
-   Cualquier producto textil.

**Respuesta:** pendiente.

## 12.2. Construcción de patrones

**Pregunta 13:** ¿Cómo se construirán los patrones?

Opciones:

-   Dibujo manual.
-   Construcción mediante medidas y fórmulas.
-   Patronaje paramétrico.
-   Bloques base transformables.
-   Combinación de todos los métodos.

**Respuesta:** pendiente de confirmación detallada.

## 12.3. Escalado industrial

**Pregunta 14:** ¿Qué nivel de escalado se necesita?

Opciones:

-   Escalado manual punto por punto.
-   Escalado automático mediante reglas.
-   Tablas de tallas configurables.
-   Escalado multidireccional.
-   Escalado por puntos, líneas y curvas.
-   Escalado por modelos y familias de prendas.

**Respuesta:** pendiente.

**Pregunta 15:** ¿Qué sistemas de tallas se necesitan?

-   Europeo.
-   Español.
-   Italiano.
-   Francés.
-   Reino Unido.
-   Estados Unidos.
-   Tallas internacionales XS, S, M, L, XL.
-   Sistemas personalizados de empresa.

También se debe confirmar si el usuario podrá crear sus propios sistemas
de tallas.

**Respuesta:** pendiente.

## 12.4. Marcadas

**Pregunta 16:** ¿Qué funciones deberá tener el módulo?

-   Colocación manual.
-   Giro y movimiento de patrones.
-   Distribución automática.
-   Optimización del consumo.
-   Tejidos de una o dos direcciones.
-   Cuadros, rayas y estampados.
-   Tejidos al lomo.
-   Porcentaje de aprovechamiento.
-   Marcadas con varias tallas y modelos.

**Respuesta:** pendiente de confirmación.

## 12.5. Espacio de trabajo

**Pregunta 17:** ¿Se desean todas estas opciones?

-   Paneles acoplables.
-   Paneles flotantes.
-   Ventanas independientes.
-   Varias pestañas de proyectos.
-   Varios patrones abiertos simultáneamente.
-   Comparación entre tallas.
-   Pantalla completa.
-   Distribuciones personalizadas guardables.

**Respuesta:** pendiente de confirmación.

## 12.6. Tecnología

Queda pendiente elegir:

-   Lenguaje de programación.
-   Framework de interfaz.
-   Motor de renderizado.
-   Motor geométrico.
-   Sistema de almacenamiento.
-   Herramientas de pruebas.
-   Sistema de compilación e instalador.

La selección se hará tras comparar rendimiento, seguridad,
compatibilidad, licencias y mantenimiento.

## 12.7. Identidad y publicación

Pendiente:

-   Verificar disponibilidad del nombre GEBECAD.
-   Definir logotipo e identidad visual.
-   Elegir licencia no comercial definitiva.
-   Determinar titularidad y gestión de derechos de autor.
-   Definir normas de contribución y aceptación de cambios.

------------------------------------------------------------------------

# 13. Reglas para mantener actualizado este documento

1.  Este archivo será la referencia central de requisitos del proyecto.
2.  Toda decisión confirmada se reflejará en la sección 11.
3.  Las ideas pendientes permanecerán identificadas como pendientes.
4.  No se marcará una función como implementada hasta que exista código
    y haya superado sus pruebas.
5.  Los cambios importantes deberán registrar fecha, motivo e impacto.
6.  No se eliminarán requisitos confirmados sin una decisión explícita.
7.  La seguridad, la fiabilidad, la precisión, el rendimiento y la
    facilidad de uso (0.8) seguirán siendo los pilares prioritarios.
8.  La documentación técnica deberá mantenerse sincronizada con el
    comportamiento real de la aplicación.

------------------------------------------------------------------------

# 14. Registro de cambios del documento

  -----------------------------------------------------------------------
  Fecha        Cambio                     Motivo e impacto
  ------------ -------------------------- -------------------------------
  2026-12-01   D-021 a D-025; D-017       Decisiones del usuario.
               sustituida; secciones      Reduce el alcance, fija la
               2.1, 4.1, 4.3 y 5.2        tecnología y añade el botón
               actualizadas               de actualización.
  2026-12-02   D-026; nuevo pilar 0.8     Decisión del usuario. Se
               (facilidad, soltura y      aplica a lo nuevo y obliga a
               fluidez)                   revisar lo ya construido.
  2026-12-02   Versión 0.11: cinta por     Decisiones del usuario: cinta
               tareas, barra rápida,      (opción A), catálogo único de
               guía del paso, Ctrl+K,     comandos y teclas de AccuMark
               pop-up de valores          (M = Rectángulo; Mover en X).
               exactos y calculadora
  2026-12-02   Sección 2.3: paridad con   Decisión del usuario: hacer
               AccuMark e inventario de   todo lo que hace AccuMark,
               los vídeos; D-027          mejor; siempre en cm.
  2026-12-03   Versión 0.12: modificar    D-028 y D-029. Herramientas
               líneas y puntos; D-028,    de la pestaña Modificar
               D-029                      (Líneas, Curva, Puntos).
  2026-12-03   Versión 0.12.1: avisos     Petición del usuario: los
               con el diseño de la app    avisos de Windows enseñaban
                                          «**» y botones «Sí / No».
  2026-12-03   Versión 0.13: construir    D-030 y D-031.
               piezas (trazo, lomo,
               desdoblar, espejo, cortar,
               unir); D-030, D-031
  2026-12-03   Versión 0.13.1: revisión   Petición del usuario tras
               de todas las herramientas  probarlas: «ratón o valor»,
                                          arrastrar, selección por área,
                                          avisos visibles.
  2026-12-03   Versión 0.13.2 (arreglos)  Borrar, arrastre con vista
               y 0.14: colocar piezas;    previa, aviso flotante.
               D-032
  2026-12-03   Versiones 0.14.1 y 0.15:   Barra personalizable, más
               acabado de pieza; D-033    valores en el pop-up; taladros,
                                          anotaciones, piquete en ángulo,
                                          bies, margen en un tramo.
  -----------------------------------------------------------------------

------------------------------------------------------------------------

## Fin del borrador inicial

**GEBECAD Professional --- Documento maestro de especificaciones.**

Este documento es el punto de partida del proyecto. Se ampliará
progresivamente con las respuestas del usuario, el diseño detallado de
cada herramienta, la arquitectura técnica y los criterios de aceptación
de cada módulo.
