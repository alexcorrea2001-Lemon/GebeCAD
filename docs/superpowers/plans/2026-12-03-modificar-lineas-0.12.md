# Modificar líneas y puntos (0.12) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Líneas mixtas (cada punto intermedio esquina o curva, formato v6) y las herramientas de Modificar líneas y puntos de la especificación 0.12.

**Architecture:** El núcleo gana un modelo de línea mixta (`LineEntity.Corners`), una geometría de línea por tramos (`LineGeometry`), un comando genérico de edición por lotes (`EditBatch` + `ApplyEditCommand`) y funciones puras que construyen cada lote (`LineEdits`, `PointEdits`). La app añade una herramienta WPF por operación que solo elige líneas/puntos, lee valores y ejecuta el lote. Todo pasa por el catálogo único de la 0.11.

**Tech Stack:** C# 14 / .NET 10, WPF, xUnit (local: `/home/claude/t.sh <filtro>`; CI de Windows con prueba de humo).

**Spec:** `docs/superpowers/specs/2026-12-03-modificar-lineas-0.12-design.md`

## Global Constraints

- Unidades internas en mm; la interfaz siempre en cm (sin pulgadas ni fracciones).
- Todo cambio del documento por comandos deshacibles que validan antes de tocar nada; si falla lanzan `ArgumentException` con un mensaje en español para el usuario y el documento no cambia.
- Formato `.gbc` versión 6; los v1–v5 se siguen abriendo sin cambiar ninguna forma.
- Un archivo v5 abierto, guardado como v6 y reabierto conserva la geometría (tolerancia 1e-6 mm).
- Las operaciones que dicen conservar la forma (cortar, añadir punto, unir, recortar curva) la conservan con desviación ≤ 0,1 mm.
- Ningún código, icono, nombre de pantalla ni texto copiado de AccuMark.
- Fluidez: con 200 líneas, mover el ratón con cualquier herramienta no recalcula nada que no haya cambiado (caché de geometría actual).
- Mensajes de commit terminan con las líneas de atribución de la sesión.

## Review Focus

1. Cortar o unir una línea usada por dos piezas a la vez (contorno compartido): ambas piezas quedan válidas, o la operación se rechaza nombrando la pieza.
2. Deshacer y rehacer cada operación varias veces seguidas: el documento vuelve exactamente al estado anterior (ids incluidos) y rehacer no reserva ids nuevos.
3. Líneas con el mismo punto al inicio y al final, o dos líneas que comparten los dos extremos, en Unir y Mover paralelo.
4. Curvas muy cortas (< 1 mm) o con puntos casi coincidentes al cortar, recortar y reducir puntos: mensaje claro, nunca excepción no controlada.
5. Puntos con regla de escalado en todas las operaciones: los movidos conservan la regla; los nuevos la interpolan; la vista de todas las tallas no salta.

---

### Task 1: Modelo de línea mixta

**Files:**
- Modify: `src/GebeCAD.Core/Model/LineEntity.cs`, `src/GebeCAD.Core/Model/PatternDocument.cs`, `src/GebeCAD.Core/Commands/AddGeometryCommand.cs`, `src/GebeCAD.Core/Construction/Construct.cs`
- Create: `src/GebeCAD.Core/Geometry/LineGeometry.cs`
- Test: `tests/GebeCAD.Core.Tests/Geometry/LineGeometryTests.cs`, `tests/GebeCAD.Core.Tests/Model/MixedLineTests.cs`

**Interfaces:**
- Produces:
  - `LineEntity(int id, IReadOnlyList<int> pointIds, LineKind kind, IReadOnlyCollection<int>? corners = null)`; `IReadOnlySet<int> Corners` (índices de puntos intermedios que son esquina; vacío por defecto; índices fuera de 1..Count-2 → `ArgumentException`); `bool IsCorner(int vertexIndex)` (extremos → true); `LineEntity WithPoints(IReadOnlyList<int> ids, IReadOnlyCollection<int> corners)` (mismo id; Kind = Straight si 2 puntos, si no Curve); `string KindLabel` = «Recta» (2 puntos), «Línea con esquinas» (todas las intermedias esquina), «Curva» (resto). `Equals` incluye `Corners`.
  - `LineGeometry.Sample(IReadOnlyList<Vec2> vertices, IReadOnlySet<int> corners, int segmentsPerSpan = CatmullRom.DefaultSegmentsPerSpan) : IReadOnlyList<Vec2>` — parte en esquinas; tramo de 2 puntos = recta; ≥3 = `CatmullRom.Sample`.
  - `LineGeometry.VertexAlongs(IReadOnlyList<Vec2> vertices, IReadOnlySet<int> corners) : double[]` — distancia a lo largo de cada vértice.
  - `LineGeometry.OffsetVertices(IReadOnlyList<Vec2> vertices, IReadOnlySet<int> corners, double distance) : Vec2[]` — vértices desplazados a la izquierda (`distance` > 0) por la normal de la línea muestreada; en esquinas, inglete de los dos tramos (mismo límite que `Polyline.Offset`).
  - `PatternDocument.LinePolyline` usa `LineGeometry.Sample`.
  - `AddGeometryCommand` acepta en cada línea `(LineKind Kind, IReadOnlyList<VertexRef> Vertices, IReadOnlyCollection<int>? Corners)`; el constructor actual de 2 elementos se mantiene (sin esquinas).
  - `Construct.Parallel` usa `OffsetVertices` y copia `Corners`.

- [ ] **Step 1: Pruebas que fallan**

```csharp
[Fact] public void Una_linea_con_esquina_es_dos_rectas()
{   var s = LineGeometry.Sample([new(0,0), new(10,0), new(10,10)], new HashSet<int>{1});
    Assert.Equal(3, s.Count); Assert.True(s[1].NearlyEquals(new(10,0))); }
[Fact] public void Una_curva_sin_esquinas_es_igual_que_antes()
{   Vec2[] v = [new(0,0), new(50,30), new(100,0), new(150,40)];
    var a = LineGeometry.Sample(v, new HashSet<int>()); var b = CatmullRom.Sample(v);
    Assert.Equal(b.Count, a.Count); for (var i = 0; i < a.Count; i++) Assert.True(a[i].NearlyEquals(b[i])); }
[Fact] public void Esquina_en_medio_de_curva_parte_en_dos_curvas()
{   Vec2[] v = [new(0,0), new(20,15), new(40,0), new(60,15), new(80,0)];
    var s = LineGeometry.Sample(v, new HashSet<int>{2});
    var left = CatmullRom.Sample(v[..3]); Assert.True(s[left.Count - 1].NearlyEquals(v[2])); }
[Fact] public void VertexAlongs_de_recta_en_L() =>
    Assert.Equal([0, 10, 20], LineGeometry.VertexAlongs([new(0,0), new(10,0), new(10,10)], new HashSet<int>{1}));
[Fact] public void Offset_de_esquina_es_inglete()
{   var o = LineGeometry.OffsetVertices([new(0,0), new(10,0), new(10,10)], new HashSet<int>{1}, 1);
    Assert.True(o[1].NearlyEquals(new(9,1))); }
```

Y en `MixedLineTests`: índice de esquina 0 o Count-1 → `ArgumentException`; `KindLabel` de los tres casos; dos líneas que solo difieren en `Corners` no son `Equals`; `AddGeometryCommand` con esquinas crea la línea con esas esquinas y `LinePolyline` pasa exactamente por la esquina; `Construct.Parallel` de una L a 1 cm da una L con la esquina en inglete.

- [ ] **Step 2:** `/home/claude/t.sh LineGeometry` y `/home/claude/t.sh MixedLine` — Expected: no compila / FAIL.
- [ ] **Step 3:** Implementar. `ValidatePointCount` sin cambios (recta = 2, curva ≥ 3).
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 5:** Commit `feat(core): líneas con puntos de esquina o curva`.

### Task 2: Formato v6

**Files:**
- Modify: `src/GebeCAD.Core/IO/GbcSerializer.cs`
- Test: `tests/GebeCAD.Core.Tests/IO/GbcSerializerTests.cs`

**Interfaces:**
- Consumes: `LineEntity.Corners` (Task 1).
- Produces: `GbcSerializer.FormatVersion = 6`; cada línea escribe `"corners": [índices]` solo si no está vacío; lectura de `corners` solo con versión ≥ 6 (índices fuera de rango → «esquina de línea no válida»).

- [ ] **Step 1: Pruebas que fallan:** `Guarda_y_lee_esquinas` (línea de 4 puntos con esquina 2 → misma `Corners` tras ida y vuelta); `Un_v5_se_abre_con_la_misma_geometria` (JSON v5 literal con una curva de 4 puntos → `LinePolyline` igual punto a punto, 1e-6, a `CatmullRom.Sample`); `Esquina_fuera_de_rango_se_rechaza` (`GbcFormatException`); `Guarda_version_6`.
- [ ] **Step 2:** `/home/claude/t.sh GbcSerializer` — Expected: FAIL.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan (ajustar la prueba existente que fija la versión 5 a 6).
- [ ] **Step 5:** Commit `feat(core): formato v6 con esquinas de línea`.

### Task 3: Edición por lotes deshacible

**Files:**
- Create: `src/GebeCAD.Core/Commands/EditBatch.cs`, `src/GebeCAD.Core/Commands/ApplyEditCommand.cs`
- Modify: `src/GebeCAD.Core/Model/PatternDocument.cs` (añadir `internal void ReplaceLine(LineEntity l)` que conserva el orden e invalida la geometría)
- Test: `tests/GebeCAD.Core.Tests/Commands/ApplyEditCommandTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class EditBatch` con: `List<(int Id, Vec2 Position, IReadOnlyList<Vec2>? Grade)> AddedPoints`, `Dictionary<int, Vec2> MovedPoints`, `HashSet<int> RemovedPoints`, `List<LineEntity> AddedLines`, `List<LineEntity> ReplacedLines`, `HashSet<int> RemovedLines`, `List<PieceEntity> ReplacedPieces`, `HashSet<int> RemovedPieces`, `string? Note` (mensaje informativo para la barra de estado), `int NewId(PatternDocument doc)` (reserva con `doc.AllocateId()`).
  - `public sealed class ApplyEditCommand(string description, Func<PatternDocument, EditBatch> build) : ICommand` con `EditBatch? Batch` (tras `Do`). `Do`: construye el lote solo la primera vez (rehacer reutiliza ids), valida todo (coordenadas `IsWithinLimits`, puntos referidos existen o se añaden, ningún punto borrado sigue en uso, `ValidatePointCount`, cada pieza reemplazada usa líneas existentes) y solo entonces aplica: puntos añadidos → líneas añadidas/reemplazadas → piezas → borrados. `Undo` restaura exactamente (posiciones, reglas, líneas y piezas previas, puntos y líneas borrados en su sitio).

- [ ] **Step 1: Pruebas que fallan:** lote que mueve un punto, reemplaza una línea y añade un punto → `Undo` deja el documento igual (comparar posiciones, `Lines` y `Pieces` con `Equals`); `Redo_no_reserva_ids_nuevos` (`NextId` igual tras undo+redo); `Lote_invalido_no_cambia_nada` (línea que usa un punto inexistente → `ArgumentException`, `Points`/`Lines` intactos); `No_se_borra_un_punto_en_uso`.
- [ ] **Step 2:** `/home/claude/t.sh ApplyEdit` — Expected: FAIL.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 5:** Commit `feat(core): comando de edición por lotes`.

### Task 4: Ayudas de línea: partir, conservar forma, escalado y piezas

**Files:**
- Create: `src/GebeCAD.Core/Construction/LineParts.cs`
- Test: `tests/GebeCAD.Core.Tests/Construction/LinePartsTests.cs`

**Interfaces:**
- Consumes: `LineGeometry`, `EditBatch`.
- Produces (todas `public static` en `LineParts`):
  - `IReadOnlyList<Vec2>? InterpolateGrade(PointEntity a, PointEntity b, double t)` — null si alguno no tiene regla; si no, `a.Grade[i]*(1-t) + b.Grade[i]*t`.
  - `(int[] Ids, HashSet<int> Corners) KeepShape(PatternDocument doc, EditBatch batch, IReadOnlyList<int> ids, IReadOnlyCollection<int> corners, IReadOnlyList<Vec2> target, double toleranceMm = 0.1)` — si la línea definida por `ids/corners` (posiciones del documento o de `batch.AddedPoints`) se separa de la polilínea `target` más de `toleranceMm`, inserta en el tramo peor un punto nuevo sobre `target` (con regla interpolada entre sus vecinos), y repite (máx. 30). Devuelve la lista final.
  - `double Deviation(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)` — distancia máxima simétrica entre polilíneas.
  - `PieceEntity SplitEdge(PieceEntity piece, int lineId, int firstId, int secondId, double firstLengthMm)` — sustituye el tramo por dos (respetando `Reversed`, mismo margen) y reparte piquetes: `along ≤ firstLengthMm` → primera con el mismo `along`; resto → segunda con `along - firstLengthMm`.
  - `PieceEntity MergeEdges(PieceEntity piece, IReadOnlyList<int> lineIds, int newLineId, IReadOnlyList<double> lengthsMm, IReadOnlyList<bool> reversedInNew, out bool seamsDiffered)` — exige que sean tramos seguidos en la pieza (en un sentido u otro); si no, `ArgumentException("La pieza «X» no tiene esas líneas seguidas.")`. Margen = el del primero; piquetes trasladados al `along` de la línea nueva.

- [ ] **Step 1: Pruebas que fallan:** `InterpolateGrade` a mitad → media exacta y null si falta una; `KeepShape` sobre la primera mitad de una curva de 5 puntos partida a 40 % deja `Deviation ≤ 0.1` respecto al trozo de la original; `SplitEdge` con tramo invertido conserva el sentido y reparte un piquete a 30 mm de una línea de 100 cortada a 60 (→ primera, 30) y otro a 80 (→ segunda, 20); `MergeEdges` rechaza tramos no seguidos con el nombre de la pieza; con márgenes 10 y 20 devuelve margen 10 y `seamsDiffered = true`.
- [ ] **Step 2:** `/home/claude/t.sh LineParts` — Expected: FAIL.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 5:** Commit `feat(core): ayudas para partir líneas sin cambiar su forma`.

### Task 5: Cortar línea, añadir y quitar punto, esquina/curva

**Files:**
- Create: `src/GebeCAD.Core/Construction/LineEdits.cs`
- Test: `tests/GebeCAD.Core.Tests/Construction/LineEditsSplitTests.cs`

**Interfaces:**
- Consumes: Tasks 3–4.
- Produces (`public static` en `LineEdits`, todos devuelven `ApplyEditCommand`):
  - `Split(PatternDocument doc, int lineId, bool fromStart, double distanceMm)` — distancia en (0, largo) exclusivo, con el mismo mensaje que `PointOnLine`; si cae a ≤ 0,01 mm de un vértice intermedio, corta en él sin punto nuevo. Dos líneas: la primera conserva el id; la segunda es nueva. Piezas con `SplitEdge`. Descripción «Cortar línea».
  - `SplitPercent(PatternDocument doc, int lineId, bool fromStart, double percent)` (0–100 exclusivo).
  - `SplitAtPoint(PatternDocument doc, int lineId, int pointId)` — el punto debe ser vértice intermedio de la línea o estar a ≤ 0,01 mm de ella; si no, «Ese punto no está sobre la línea.».
  - `InsertPoint(PatternDocument doc, int lineId, double alongMm)` — «Añadir punto»; el punto nuevo es «curva» si cae en un tramo curvo y «esquina» si cae en un tramo recto (la forma no cambia); `KeepShape` sobre la línea.
  - `RemovePoint(PatternDocument doc, int lineId, int pointId)` — solo intermedios («Ese punto es un extremo; para acortar usa Cambiar largo.»); la línea de 3 puntos pasa a recta; si nadie más usa el punto, se borra. Piquetes conservan su `along` recortado al nuevo largo.
  - `ToggleCorner(PatternDocument doc, int lineId, int pointId)` — solo intermedios; «Esquina / curva».

- [ ] **Step 1: Pruebas que fallan:** recta de 100 cortada a 30 desde Fin → dos rectas de 70 y 30 que comparten el punto nuevo; curva cortada a 50 % → dos líneas cuya unión se desvía ≤ 0,1 mm de la original; corte en un vértice intermedio no crea punto; corte de línea de contorno de pieza → la pieza tiene un tramo más y el mismo área de costura (±0,01 mm²·10³); misma línea en dos piezas → ambas actualizadas; punto nuevo entre extremos con reglas recibe la media; `Undo` deja todo igual; `RemovePoint` de un extremo → mensaje; `ToggleCorner` dos veces vuelve a la línea original (`Equals`); `InsertPoint` en recta deja `LinePolyline` igual.
- [ ] **Step 2:** `/home/claude/t.sh LineEditsSplit` — Expected: FAIL.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 5:** Commit `feat(core): cortar líneas y editar sus puntos`.

### Task 6: Unir líneas

**Files:**
- Modify: `src/GebeCAD.Core/Construction/LineEdits.cs`
- Test: `tests/GebeCAD.Core.Tests/Construction/LineEditsJoinTests.cs`

**Interfaces:**
- Produces: `LineEdits.Join(PatternDocument doc, IReadOnlyList<int> lineIds)` → `ApplyEditCommand` «Unir líneas». Al menos 2 líneas distintas, cada una comparte un extremo con la siguiente (se invierte la que haga falta); si no, «Las líneas no están seguidas (la 2.ª no empieza donde acaba la 1.ª).». La nueva línea conserva el id de la primera, sus puntos de unión son esquina y las demás se borran. No se puede cerrar sobre sí misma (inicio = fin): «Unir no puede cerrar la línea sobre sí misma.». Piezas: `MergeEdges`; si alguna pieza usa solo parte de las líneas, se rechaza nombrándola. `Batch.Note` = «Las costuras eran distintas; se ha usado la de la primera línea.» cuando corresponda.

- [ ] **Step 1: Pruebas que fallan:** dos rectas en L → una línea de 3 puntos con esquina y `LinePolyline` idéntica a la unión de las dos; curva + recta dibujada al revés → unión correcta con el sentido de la primera; tres líneas; no seguidas → mensaje; cerrar → mensaje; contorno de pieza → pieza con un tramo menos, piquetes en la misma posición absoluta (comparar `NotchGeometry` antes/después, 1e-6); `Undo`.
- [ ] **Step 2:** `/home/claude/t.sh LineEditsJoin` — Expected: FAIL.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 5:** Commit `feat(core): unir líneas sin cambiar su forma`.

### Task 7: Cambiar largo

**Files:**
- Modify: `src/GebeCAD.Core/Construction/LineEdits.cs`
- Test: `tests/GebeCAD.Core.Tests/Construction/LineEditsLengthTests.cs`

**Interfaces:**
- Produces: `public enum LengthMode { Add, Total }`; `LineEdits.ChangeLength(PatternDocument doc, int lineId, bool atStart, LengthMode mode, double valueMm)` → «Cambiar largo». El extremo elegido conserva su id y se mueve (las líneas que lo usan lo siguen). Largo final > 0,1 mm («La línea quedaría sin largo.»). Tramo final recto: el extremo se desplaza por su dirección. Tramo curvo al acortar: corte por la curva, se quitan de la línea los vértices que quedan fuera (y se borran si nadie más los usa), `KeepShape` sobre el trozo que queda. Tramo curvo al alargar: el extremo se desplaza `d` por la tangente final y `d` se ajusta por bisección hasta que el largo coincida (error < 0,01 mm, máx. 60 iteraciones). Piquetes de piezas: los que quedarían fuera se quitan; si `atStart`, los demás se desplazan con el cambio de largo.

- [ ] **Step 1: Pruebas que fallan:** recta de 100 «Add» 25 por el fin → 125 y el inicio no se mueve; «Total» 40 por el inicio → 40; curva acortada 30 → largo original-30 (±0,01) y forma del trozo restante ≤ 0,1 mm; curva alargada 20 → +20 (±0,01); valor que deja largo ≤ 0 → mensaje; la línea vecina que comparte el extremo lo sigue; `Undo`.
- [ ] **Step 2:** `/home/claude/t.sh LineEditsLength` — Expected: FAIL.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 5:** Commit `feat(core): cambiar el largo de una línea`.

### Task 8: Mover paralelo, mover, girar y hacer paralela

**Files:**
- Modify: `src/GebeCAD.Core/Construction/LineEdits.cs`
- Test: `tests/GebeCAD.Core.Tests/Construction/LineEditsMoveTests.cs`

**Interfaces:**
- Produces:
  - `LineEdits.MoveParallel(PatternDocument doc, int lineId, double distanceMm, Vec2 sideHint)` — «Mover paralelo»; vértices con `OffsetVertices` del lado de `sideHint` (misma regla que `Construct.SideSign`). En cada extremo: si exactamente una línea más usa ese punto, su tramo junto a ese punto es recto (2 puntos o vértice vecino esquina) y la recta infinita de ese tramo corta la recta tangente del extremo desplazado, el extremo va a ese cruce; si no, al desplazado. Si los dos extremos de la línea son el mismo punto o otra línea comparte ambos extremos, se trata cada extremo igual (sin bucles).
  - `LineEdits.Translate(PatternDocument doc, int lineId, Vec2 delta)` — «Mover línea».
  - `LineEdits.Rotate(PatternDocument doc, int lineId, bool pivotAtStart, double angleDegrees)` — «Girar línea»; positivo = antihorario (Y del mundo hacia arriba).
  - `LineEdits.MakeParallel(PatternDocument doc, int referenceLineId, int lineId, bool pivotAtStart)` — «Hacer paralela»; ambas de un solo tramo recto («Hacer paralela solo funciona con rectas.»); gira el mínimo (elige el sentido de la referencia o su opuesto, el más cercano).
  - Todas conservan la regla de escalado de los puntos movidos.

- [ ] **Step 1: Pruebas que fallan:** rectángulo 500×700 (de `Construct.Rectangle`), bajo movido 30 hacia dentro → costados rectos de 670 y el bajo de 500 (criterio de aceptación de la spec); bajo con vecino curvo → el extremo solo se desplaza; dos líneas en un extremo → solo se desplaza; `Translate` (10, -5) mueve todos los vértices; `Rotate` 90° de (0,0)-(100,0) sobre el inicio → fin en (0,100); `MakeParallel` de una recta a 80° sobre una horizontal → horizontal con el mismo largo; curva en `MakeParallel` → mensaje; `Undo` en todas.
- [ ] **Step 2:** `/home/claude/t.sh LineEditsMove` — Expected: FAIL.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 5:** Commit `feat(core): mover paralelo, mover, girar y hacer paralela`.

### Task 9: Copiar, espejo, puntos y reducir puntos

**Files:**
- Modify: `src/GebeCAD.Core/Construction/LineEdits.cs`
- Create: `src/GebeCAD.Core/Construction/PointEdits.cs`
- Test: `tests/GebeCAD.Core.Tests/Construction/LineEditsCopyTests.cs`, `tests/GebeCAD.Core.Tests/Construction/PointEditsTests.cs`

**Interfaces:**
- Produces:
  - `LineEdits.Copy(PatternDocument doc, int lineId, Vec2 delta)` → `AddGeometryCommand` «Copiar línea» (puntos nuevos, mismas esquinas; delta nulo → «Indica cuánto desplazar la copia.»).
  - `LineEdits.Mirror(PatternDocument doc, int lineId, int axisLineId)` → `AddGeometryCommand` «Línea espejo»; el eje debe ser un solo tramo recto; vértices que caen sobre el eje reutilizan el punto existente si coincide (≤ 0,01 mm).
  - `LineEdits.Reduce(PatternDocument doc, IReadOnlyList<int> lineIds, double toleranceMm = 0.5)` → `ApplyEditCommand` «Reducir puntos»; quita vértices intermedios no esquina que no use otra línea, de uno en uno, mientras `Deviation` respecto a la original ≤ tolerancia; `Batch.Note` = «Se han quitado N puntos.» (o «No había puntos que quitar.» y lote vacío); tolerancia fuera de (0, 50] → mensaje.
  - `PointEdits.MovePoints(PatternDocument doc, IReadOnlyCollection<int> pointIds, Vec2 delta)` → «Mover puntos».
  - `PointEdits.Align(PatternDocument doc, int firstId, int secondId, IReadOnlyCollection<int> pointIds)` → «Alinear puntos»; cada punto a su proyección sobre la recta firstId–secondId; los dos de referencia no se mueven; puntos de referencia coincidentes → mensaje.

- [ ] **Step 1: Pruebas que fallan:** copia de una L desplazada (10,0) → mismas esquinas y puntos nuevos; espejo de (0,10)-(10,20) sobre el eje X → (0,-10)-(10,-20); curva de 40 puntos casi recta reducida → quedan 2 puntos y `Note` con el número; curva en S → no se quita nada que desvíe > 0,5; esquinas nunca se quitan; `MovePoints` de 3 puntos; `Align` sobre horizontal → todas las Y iguales a la de referencia; `Undo`.
- [ ] **Step 2:** `/home/claude/t.sh LineEditsCopy` y `/home/claude/t.sh PointEdits` — Expected: FAIL.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 5:** Commit `feat(core): copiar, espejo, reducir y alinear`.

### Task 10: Catálogo, teclas de AccuMark y buscador

**Files:**
- Modify: `src/GebeCAD.Core/Ui/UiCommand.cs`, `src/GebeCAD.Core/Ui/CommandCatalog.cs`, `src/GebeCAD.Core/Ui/CommandSearch.cs`
- Create: `src/GebeCAD.Core/Ui/Shortcut.cs`
- Test: `tests/GebeCAD.Core.Tests/Ui/CommandCatalogTests.cs`, `tests/GebeCAD.Core.Tests/Ui/ShortcutTests.cs`

**Interfaces:**
- Produces:
  - `UiCommand` gana `public string? AltKey { get; init; }` (segunda tecla, mostrada en atajos y en la ayuda del botón).
  - `Shortcut.Format(bool ctrl, bool shift, bool alt, string key) : string` → «Ctrl+Mayús+Alt+F9» en ese orden; `key` ya normalizada («F9», «7», «A»).
  - Comandos nuevos (id, nombre, pestaña, grupo): `moveParallel` «Mover paralelo» Modificar/Líneas; `moveLine` «Mover línea» Modificar/Líneas; `rotateLine` «Girar línea» Modificar/Líneas; `makeParallel` «Hacer paralela» Modificar/Líneas; `changeLength` «Cambiar largo» Modificar/Líneas; `splitLine` «Cortar línea» Modificar/Líneas; `joinLines` «Unir líneas» Modificar/Líneas (AltKey «Ctrl+F9»); `addPoint` «Añadir punto» Modificar/Curva; `removePoint` «Quitar punto» Modificar/Curva; `toggleCorner` «Esquina / curva» Modificar/Curva; `reducePoints` «Reducir puntos» Modificar/Curva; `move` pasa al grupo Modificar/Puntos; `movePoints` «Mover puntos» Modificar/Puntos; `alignPoints` «Alinear puntos» Modificar/Puntos; `copyLine` «Copiar línea» Crear/Línea; `mirrorLine` «Línea espejo» Crear/Línea. AltKey en existentes: `rectangle` «Mayús+F6», `line` «Alt+7», `curve` «Alt+8», `parallel` «Ctrl+F4». Letras nuevas solo si no chocan con las existentes; si no, sin letra. Todas de tipo Tool, con palabras clave y descripción en español.
  - `ShortName` para los nombres > 13 letras.
  - `CommandSearch.Find`: si hay alguna coincidencia de puntuación 0–2, las de puntuación 3 (solo descripción o contenido) no se devuelven.

- [ ] **Step 1: Pruebas que fallan:** cada id nuevo existe en su pestaña y grupo; ninguna tecla ni AltKey repetida; `Shortcut.Format(true,false,false,"F9") == "Ctrl+F9"`; `Find("pa")` no contiene `curve`; `Find("unir")` primero `joinLines`; todos los `ShortName` ≤ 13.
- [ ] **Step 2:** `/home/claude/t.sh CommandCatalog` y `/home/claude/t.sh Shortcut` — Expected: FAIL.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 5:** Commit `feat(core): catálogo de Modificar y teclas de AccuMark`.

### Task 11: Herramientas de líneas en la app

**Files:**
- Create: `src/GebeCAD.App/Tools/SplitLineTool.cs`, `JoinLinesTool.cs`, `ChangeLengthTool.cs`, `MoveParallelTool.cs`, `MoveLineTool.cs`, `RotateLineTool.cs`, `MakeParallelTool.cs`, `CopyLineTool.cs`, `MirrorLineTool.cs`
- Modify: `src/GebeCAD.App/MainWindow.xaml.cs` (registro en `tools`), `src/GebeCAD.App/Chrome/ValuePopup.cs` (botón «Mitad» para `ILineMeasureTool` → valor «50%» y aceptar), `src/GebeCAD.App/MainWindow.xaml.cs` (`MainWindow.xaml.cs:261` usa `KindLabel`), iconos nuevos en `Theme/Theme.xaml`.

**Interfaces:**
- Consumes: `LineEdits.*` (Tasks 5–9), catálogo (Task 10), `ILineMeasureTool`, `ToolInputs`, `Preview`.
- Produces: una herramienta por id del catálogo. Reglas comunes: `Hint` empieza por «Nombre: » y dice el paso; vista previa ejecutando la construcción sobre `editor.Document` sin aplicarla (dibujar las líneas resultantes del lote); al ejecutar, si `Batch.Note` no es null se muestra en la barra de estado; errores con `report`.
  - `SplitLineTool : ILineMeasureTool` — campos «Distancia (cm o %)», casilla «Es un porcentaje (%)»; clic sobre un punto de la línea = `SplitAtPoint`.
  - `JoinLinesTool` (`UsesFinish`) — clics acumulan líneas resaltadas; Finish ejecuta `Join`.
  - `ChangeLengthTool : ILineMeasureTool` — campo «Cantidad (cm)», casilla «Es el largo total»; flecha en el extremo que cambia.
  - `MoveParallelTool` — campo «Distancia (cm)»; primer clic línea, segundo clic lado.
  - `MoveLineTool`, `CopyLineTool` — campos «Desplazamiento X (cm)», «Desplazamiento Y (cm)»; primer clic línea, segundo clic punto base, tercero destino (o valores).
  - `RotateLineTool` — campo «Ángulo (°)»; clic cerca del extremo que hace de eje.
  - `MakeParallelTool`, `MirrorLineTool` — dos clics (referencia/eje y línea).

- [ ] **Step 1:** Ampliar `RunUiSmokeTest` (MainWindow.Smoke.cs) con comprobaciones que fallan: sobre el rectángulo del documento de prueba, `Execute("splitLine")` + pop-up en el bajo + botón Mitad → hay una línea más y el punto nuevo está a mitad; `Execute("joinLines")`, clic en las dos mitades y clic derecho → vuelve a haber el número de líneas inicial; `Execute("moveParallel")` sobre el bajo con 3 cm → los costados miden 30 mm menos; captura `modificar-cortar.png` con el pop-up y la flecha.
- [ ] **Step 2:** Push y `/home/claude/ci.sh` — Expected: la prueba de humo falla (herramientas inexistentes) o no compila.
- [ ] **Step 3:** Implementar las nueve herramientas y el botón Mitad.
- [ ] **Step 4:** Push y `/home/claude/ci.sh` — Expected: CI verde y la captura muestra la flecha y el botón «Mitad».
- [ ] **Step 5:** Commit `feat(app): herramientas de modificar líneas`.

### Task 12: Herramientas de curva y puntos, teclas y deshacer en gris

**Files:**
- Create: `src/GebeCAD.App/Tools/AddPointTool.cs`, `RemovePointTool.cs`, `ToggleCornerTool.cs`, `ReducePointsTool.cs`, `MovePointsTool.cs`, `AlignPointsTool.cs`
- Modify: `src/GebeCAD.App/MainWindow.xaml.cs` (registro; `Window_PreviewKeyDown` busca antes que las letras la tecla compuesta con `Shortcut.Format` en un diccionario de `AltKey`, usando `e.SystemKey` cuando `e.Key == Key.System`, y `D0–D9`/`NumPad0–9` → «0–9»), `src/GebeCAD.App/Chrome/Ribbon.cs` y `MainWindow.Commands.cs` (`internal bool IsEnabled(string id)`: undo/redo según `editor.Undo`; la cinta y la barra rápida lo consultan en `CommandStateChanged` y en `editor.Changed`), `src/GebeCAD.App/ShortcutsWindow.cs` (muestra `AltKey`).

**Interfaces:**
- Consumes: Tasks 5, 9, 10.
- Produces: `ReducePointsTool` con campo «Tolerancia (mm)» = «0,5», clic en línea o rectángulo de selección; `MovePointsTool` y `AlignPointsTool` con rectángulo de selección y Mayús+clic; `AlignPointsTool`: dos clics de referencia (Mayús en el segundo fuerza horizontal/vertical respecto al primero), luego selección y Finish.

- [ ] **Step 1:** Ampliar la prueba de humo con comprobaciones que fallan: `IsEnabled("undo")` falso con el documento recién creado y verdadero tras crear un punto; `Shortcut.Format(true,false,false,"F9")` está en el diccionario y lleva a `joinLines`; «Esquina / curva» sobre un punto intermedio de la curva de prueba cambia `Corners`; «Reducir puntos» sobre una curva de 30 puntos casi recta deja menos puntos y muestra el mensaje; captura `modificar-cinta.png` con la pestaña Modificar y `modificar-curva.png`.
- [ ] **Step 2:** Push y `/home/claude/ci.sh` — Expected: falla.
- [ ] **Step 3:** Implementar.
- [ ] **Step 4:** Push y `/home/claude/ci.sh` — Expected: CI verde; revisar todas las capturas (cinta de Modificar sin cortes a 1366 px, guía con texto, pop-up).
- [ ] **Step 5:** Commit `feat(app): curva, puntos, teclas de AccuMark y deshacer en gris`.

### Task 13: Versión 0.12.0 y documentación

**Files:**
- Modify: `Directory.Build.props` (0.12.0), `CHANGELOG.md` (entrada [0.12.0]), `docs/GEBECAD_Professional_Documento_Maestro.md` (sección 2.3: 0.12 hecho; decisiones D-027 unidades solo cm, D-028 líneas mixtas v6, D-029 Sujetar/Intercambiar/Reemplazar/Aplanar pendientes de explicación; registro de cambios).

- [ ] **Step 1:** `/home/claude/t.sh` — Expected: todas pasan.
- [ ] **Step 2:** Editar los tres archivos.
- [ ] **Step 3:** Commit `chore: versión 0.12.0`, push y `/home/claude/ci.sh` — Expected: CI verde.
