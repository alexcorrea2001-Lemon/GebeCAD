# GEBECAD 0.12 — Modificar líneas y puntos

Fecha: 3 de diciembre de 2026. Estado: pendiente de aprobación del usuario.

## 1. Intención

El usuario quiere que GEBECAD haga todo lo que hace AccuMark en patronaje (sección 2.3
del documento maestro), con un manejo más sencillo. La 0.12 cubre la pestaña Modificar de
AccuMark en su parte de líneas y puntos: lo que un patronista usa a diario para corregir y
transformar un trazo ya dibujado (subir un bajo, alargar un costado, partir una línea para
poner un piquete, unir un tramo partido, quitar puntos sobrantes de una curva).

Fuentes: captura de la pestaña Modificar (vídeo 10), apuntes del usuario (apartados 13 a 18),
transcripciones de los vídeos «Cómo trazar», 10, 13 y 20. Pilar D-026 (sección 0.8): que lo que
haces funcione, que se entienda sin haber usado un CAD, que no ate a quien tiene experiencia y
que vaya fluido.

## 2. Decisiones del usuario

- Unidad de trabajo: siempre centímetros. No se añaden pulgadas ni fracciones.
- Modelo de línea (opción 2): una línea puede mezclar tramos rectos y curvos; cada punto
  intermedio de la línea es **esquina** o **curva**. Formato de archivo v6; los v5 se siguen
  abriendo.
- Sujetar, Intercambiar, Reemplazar y Aplanar quedan fuera hasta que el usuario explique qué
  hacen (las transcripciones no lo dicen).

## 3. Enfoques considerados

1. Mantener el modelo (recta de 2 puntos o curva entera). Más rápido, pero Unir no podría
   juntar dos rectas en ángulo sin redondear la esquina, y la 0.13 obligaría a rehacerlo.
2. **Elegido.** Cada punto intermedio de una línea lleva su tipo (esquina o curva). Unir es
   siempre exacto, «Reducir puntos» tiene sentido, y la digitalización y los atributos de punto
   de la 0.13 se apoyan en esto.

## 4. Objetivos

### 4.1. Modelo de línea mixta

- Una línea es una lista ordenada de puntos (mínimo 2). Cada punto **intermedio** es esquina o
  curva; los extremos no tienen tipo.
- Geometría: la línea se parte en sus esquinas en tramos. Un tramo de 2 puntos es recto; uno de
  3 o más es la curva suave actual (Catmull-Rom centrípeta) por esos puntos, con el mismo trato
  de extremos que hoy.
- Compatibilidad: una recta de hoy es una línea de 2 puntos; una curva de hoy es una línea con
  todos los intermedios «curva». Los archivos v5 se cargan así, sin cambiar ninguna forma.
- Archivo .gbc v6: cada línea guarda, además de sus puntos, la lista de índices de sus puntos
  intermedios que son esquina. Una versión anterior de la app que abra un v6 lo rechaza con el
  mensaje que ya existe.
- La herramienta Curva sigue creando curvas (intermedios «curva») y Línea sigue creando rectas.

### 4.2. Herramientas de línea (pestaña Modificar, grupo «Líneas»)

Todas: guía del paso, valores exactos con el pop-up (izquierdo + derecho o Tab) y calculadora,
vista previa antes de aceptar, Esc cancela, un solo deshacer por operación.

1. **Mover paralelo.** Clic en la línea; el cursor indica el lado; distancia exacta en el pop-up.
   La línea se desplaza en perpendicular (las curvas, como hoy hace Paralela). En cada extremo,
   si hay exactamente otra línea que llega a ese punto y su último tramo es recto, esa línea se
   alarga o acorta en su propia dirección hasta tocar la línea movida (caso de subir el bajo:
   los costados se acortan y siguen rectos). Si el último tramo es curvo, o llegan varias
   líneas, o la prolongación no llega a cortar (líneas paralelas), el extremo se desplaza con la
   línea y las demás lo siguen.
2. **Mover línea.** Traslada la línea entera (todos sus puntos) un desplazamiento X, Y o con el
   cursor; las líneas que comparten sus puntos se deforman siguiéndolos.
3. **Girar línea.** Clic cerca del extremo que hace de eje; ángulo exacto en grados o con el
   cursor.
4. **Hacer paralela.** Primero la línea de referencia, luego la que se gira; gira sobre su
   extremo más cercano al clic y conserva su largo. Solo para líneas de un único tramo recto.
5. **Cambiar largo** (reúne Ajustar, Proyectar y Acortar). Clic cerca del extremo que cambia
   (flecha, Tab cambia de extremo). El pop-up ofrece «Añadir» (positivo alarga, negativo acorta)
   o «Largo total». Manda el tramo del extremo elegido. Tramo recto: el extremo se mueve en su
   dirección. Tramo curvo: acortar recorta por la
   propia curva (los puntos que quedan fuera se quitan de la línea); alargar desplaza el
   extremo en la dirección de la tangente final hasta que el largo medido coincide con el
   pedido (error menor de 0,01 mm).
6. **Cortar línea.** Clic en la línea; la flecha y Tab eligen desde qué extremo se mide; el
   pop-up acepta distancia en cm, porcentaje o el botón «Mitad». También vale hacer clic sobre
   un punto que ya está en la línea. Resultado: dos líneas que comparten el punto de corte.
7. **Unir líneas.** Clic en las líneas en orden (seguidas, extremo con extremo); clic derecho o
   Intro termina. Da igual el sentido en que esté dibujada cada una. Los puntos de unión quedan como esquina, así la forma no cambia ni un
   milímetro. Para suavizar una unión se usa «Esquina / curva».
8. **Copiar línea** (pestaña Crear). Copia la línea desplazada X, Y o con el cursor; los puntos
   son nuevos.
9. **Línea espejo** (pestaña Crear). Copia la línea reflejada respecto a otra línea recta.

### 4.3. Herramientas de curva y puntos (pestaña Modificar, grupos «Curva» y «Puntos»)

10. **Añadir punto a línea.** Clic en la línea donde va el punto (o valor exacto con el pop-up);
    el punto pasa a ser parte de la línea sin cambiar su forma.
11. **Quitar punto de línea.** Clic en un punto intermedio; la línea deja de pasar por él. Si
    ninguna otra línea lo usa, el punto se borra.
12. **Esquina / curva.** Clic en un punto intermedio de una línea: cambia de esquina a curva o
    al revés.
13. **Reducir puntos.** Clic en una línea o rectángulo de selección: quita los puntos
    intermedios cuya ausencia no mueve la línea más de una tolerancia (0,5 mm por defecto,
    editable en el panel). Nunca quita extremos, esquinas ni puntos que usen otras líneas. Los
    piquetes de la línea se quedan a la misma distancia del inicio. Informa de cuántos quitó.
14. **Mover puntos.** Rectángulo de selección o Mayúsculas + clic para varios puntos; los mueve
    juntos X, Y o con el cursor.
15. **Alinear puntos.** Elige dos puntos que fijan una recta y luego los que se alinean; cada
    uno se lleva al punto más cercano de esa recta. Mayúsculas al elegir el segundo punto
    obliga a horizontal o vertical.
16. **Mover punto** se queda como está (ya existe) y pasa al grupo «Puntos».

### 4.4. Piezas, piquetes y escalado

- Cortar una línea del contorno de una pieza parte ese tramo en dos tramos con la misma
  costura; los piquetes se reparten según su posición.
- Unir líneas del contorno solo si en cada pieza que las usa son tramos seguidos. El tramo
  unido toma la costura del primero; si las costuras eran distintas, la barra de estado lo dice.
  Los piquetes se conservan en su sitio.
- Si una pieza usa alguna línea de forma que la operación la rompería, la operación no se hace
  y el mensaje dice qué pieza lo impide.
- Puntos nuevos en una línea (cortar, añadir punto, cambiar largo de una curva): si los
  extremos de la línea tienen regla de escalado, el punto nuevo recibe una regla repartida en
  proporción a su posición a lo largo, para que la forma escalada no salte. Si no, sin regla.
- Las operaciones que mueven puntos conservan su regla de escalado.

### 4.5. Detalles pequeños que entran

- Botón «Mitad» en el pop-up de Punto en línea y de Cortar (vídeo 10).
- Teclas de AccuMark de las transcripciones para lo que ya existe o entra ahora: Mayús+F6
  Rectángulo, Alt+7 Línea, Alt+8 Curva, Ctrl+F4 Paralela, Ctrl+F9 Unir líneas (se conservan
  las letras actuales).
- Cinta: pestaña Modificar con grupos «Líneas», «Curva» y «Puntos»; Crear gana Copiar línea y
  Línea espejo. Todo entra en el catálogo único, así llega al buscador, a la barra rápida y a
  la lista de atajos.
- Menores pendientes de la 0.11 que se resuelven aquí: Deshacer y Rehacer en gris cuando no hay
  nada; el buscador deja de sacar resultados que solo coinciden por la descripción si hay
  coincidencias por nombre.

## 5. No objetivos

- Sujetar, Intercambiar, Reemplazar, Aplanar, Suavizando, Suavizar/Línea, Punto/Línea.
- Atributos de punto completos (marca, fuente…): 0.13. Aquí solo esquina o curva.
- Piezas (lomo, espejo de pieza, unir o cortar piezas), pinzas, digitalización.
- Pulgadas o fracciones.

## 6. Anti-objetivos (sería un fracaso aunque funcione)

- Que una operación cambie la forma de algo que el usuario no tocó (unir que redondea, abrir un
  v5 que mueve una curva).
- Que una operación deje una pieza rota o un piquete fuera de su línea.
- Que al mover el ratón con una herramienta activa se note lag con un patrón de 200 líneas.
- Que una herramienta pida un dato sin decir en la guía qué espera.

## 7. Restricciones

- C# / .NET 10, WPF; núcleo sin dependencias de WPF y probado con xUnit; la app se verifica en
  la CI de Windows con la prueba de humo y capturas.
- Unidades internas en mm; todo cambio por comandos deshacibles que validan antes de tocar el
  documento (si falla, no cambia nada).
- Sin código, iconos, nombres de pantalla ni textos copiados de AccuMark.
- El caché de geometría se invalida con cualquier cambio, como hoy.

## 8. Criterio de aceptación

- Todas las operaciones de 4.2 y 4.3 tienen pruebas de núcleo (incluidos deshacer y los casos
  con piezas, piquetes y escalado) y aparecen en la prueba de humo con captura.
- Un archivo v5 de ejemplo abre en 0.12, se guarda como v6 y vuelve a abrir con la misma
  geometría (tolerancia 1e-6 mm).
- Subir un bajo 3 cm con Mover paralelo en un rectángulo de 50 × 70 deja los costados rectos y
  de 67 cm.

## 9. Lo que se deja al constructor

- Nombres internos, reparto en archivos y orden de tareas.
- Cómo se resaltan el extremo elegido y la vista previa, siguiendo el estilo de la 0.11.
- Iconos nuevos, en el estilo de los existentes.
- Tolerancias numéricas internas, siempre por debajo de 0,01 mm en resultados visibles.
