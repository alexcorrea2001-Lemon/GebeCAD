# Pliegues, fruncidos y holgura (0.16, partes 2–4) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Abrir piezas (paralelo, cónico, en abanico), pliegues con tejado, fruncidos con medida final y holgura repartida entre piezas.

**Architecture:** Una operación común `PieceOpen` separa la pieza por una línea (movimiento rígido de un lado). Pliegue y fruncido la usan y guardan una marca en `PieceEntity` (como las pinzas). El tejado de las pinzas se generaliza a un **plegado en acordeón** (`SeamFold`), que sirve para pinzas y pliegues. La holgura no guarda marca: es un comando que mueve puntos.

**Tech Stack:** C# 14 / .NET 10, WPF (solo CI de Windows), xUnit. Warnings como errores.

**Spec:** `docs/superpowers/specs/2026-12-04-pliegues-fruncidos-holgura-0.16-design.md` (y `…pinzas-0.16-design.md` para el tejado)

## Global Constraints

- Centímetros en pantalla, mm internos; «ratón o valor»; todo cambio es un comando deshacible que valida antes.
- Formato **.gbc v9** (la 0.16 aún no se ha publicado: pliegues y fruncidos entran en el mismo v9).
- Trampas del App: alias `ICommand`; `PointOf/LineOf/PieceOf` internos del Core (el App usa `Find*`); CS9113.
- Rama `pinzas-0.16`, PR #1; verificación con `/home/claude/ci.sh` (empuja y espera el CI).
- Commits con las líneas `Co-Authored-By` y `Claude-Session` del recordatorio vigente.

## Review Focus

1. **Abrir por una línea que no cruza la pieza de lado a lado** (o que cruza 4 veces una pieza cóncava): aviso, nada cambia. Prueba en Task 1.
2. **Abanico con el punto interior muy cerca del borde** (< 3 cm) o giro > 30°: abre, pero avisa (nota del lote). Prueba en Task 2.
3. **Fruncido cuyo tramo ya mide el largo a fruncir**: solo marca, no abre (no hay que añadir tela). Prueba en Task 6.
4. **Holgura negativa** (quitar holgura): debe funcionar igual hacia dentro. Prueba en Task 7.
5. **Pieza opuesta del fruncido borrada**: el aviso desaparece sin error. Prueba en Task 6.

---

### Task 1: Abrir pieza de borde a borde (`PieceOpen`)

**Files:** Create `src/GebeCAD.Core/Construction/PieceOpen.cs`; Test `tests/GebeCAD.Core.Tests/Construction/PieceOpenTests.cs`

**Interfaces:**
- Produces: `public sealed record OpenResult(int FixedStartPointId, int FixedEndPointId, int MovedStartPointId, int MovedEndPointId, IReadOnlyList<int> BridgeLineIds)`;
  `public static SequenceCommand PieceOpen.Open(PatternDocument doc, int pieceId, Vec2 from, Vec2 to, double amountStartMm, double amountEndMm, Action<OpenResult>? done = null)`.
- Comportamiento: `from` y `to` se proyectan sobre el contorno (puntos p1, p2; si no caen a < 1 mm del contorno → «Las dos puntas tienen que estar en el borde de la pieza.»; si el segmento p1–p2 cruza el contorno en más sitios → «La línea tiene que cruzar la pieza de lado a lado una sola vez.»). Se parten las líneas en p1 y p2. El contorno queda en dos cadenas; **se mueve la que no contiene el centro del hilo** (si lo contienen las dos, la más corta). Movimiento rígido que abre `amountStartMm` en p1 y `amountEndMm` en p2, hacia fuera de la cadena fija:

```
iguales          → traslación por la normal de p1→p2 (lado de la cadena móvil) × amount
distintas        → giro alrededor de O sobre la recta p1p2, |O−p1| / |O−p2| = aStart / aEnd (O fuera del segmento,
                   del lado del menor; si aEnd = 0, O = p2), ángulo α = 2·asin(aStart / (2·|O−p1|)), sentido que abre
```
  p1 y p2 se quedan en la cadena fija; nacen p1′ y p2′ (con la regla de escalado de p1/p2 girada) en la móvil. Dos
  **puentes** rectos p1→p1′ y p2′→p2 cierran el contorno (margen = el del tramo partido). Los puntos de la cadena
  móvil giran posición y regla. Hilo, internas, taladros y textos de la parte móvil se mueven con ella (los que
  caen dentro de su polígono). Un solo deshacer.

- [ ] **Step 1: Failing tests:** rectángulo 200×100, `Open((100,0),(100,100), 20, 20)` → contorno 220 de ancho
  (área + 2000 mm² ±1e-6), puentes de 20 mm; `Open(…, 20, 0)` → abre 20 abajo y 0 arriba (p2′ = p2, un solo
  puente) y el área crece 1000 (triángulo); `Open(…, 30, 10)` → puentes de 30 y 10; el hilo sigue en la parte fija;
  línea que no llega al borde o que cruza dos veces (pieza en U) → mensajes; `Undo` restaura.
- [ ] **Step 2-4:** implement, `/home/claude/ci.sh`, commit `0.16: abrir pieza de borde a borde`

### Task 2: Abrir en abanico hasta un punto interior

**Files:** Modify `PieceOpen.cs`; Test `PieceOpenTests.cs`

**Interfaces:** `public static SequenceCommand PieceOpen.OpenToPoint(PatternDocument doc, int pieceId, Vec2 from, Vec2 pivot, double amountMm, Action<OpenResult>? done = null)`.
- `from` en el borde (p1), `pivot` dentro de la pieza (si no → «El punto final tiene que estar dentro de la pieza.»). Se prolonga la recta p1→pivot hasta el borde opuesto (q). Gira alrededor de `pivot` la cadena p1→q que no contiene el hilo, con α = 2·asin(amount / (2·|pivot−p1|)). En el lado de q la parte girada se monta sobre la fija: se busca el cruce X entre el tramo girado que llega a q′ y el tramo fijo que sale de q, se parten los dos en X y se quitan los trozos que se solapan (q–X fijo y X–q′ girado); el contorno pasa por X. Un solo puente p1→p1′. Si no hay cruce en esos dos tramos → «El abanico deforma demasiado esa zona: usa «Solo marcar».»
- Decidido con el usuario (2026-12-04): si el recorte no sale limpio, la operación entera se deshace (la pieza queda
  intacta, nunca un borde abierto) y el mensaje propone «Solo marcar». Los piquetes que caen en un trozo recortado se
  quitan y la nota lo dice («Se han quitado N piquetes del tramo recortado.»). Si el ángulo del contorno en X queda
  por debajo de 30°, nota: «La esquina del recorte queda muy aguda; revisa que se pueda coser.»
- Nota del lote (aviso, no error) si |pivot − p1| < 30 mm o α > 30°: «El giro puede deformar curvas cercanas; si no te sirve, deshaz y usa «Solo marcar».»

- [ ] **Step 1: Failing tests:** (además: piquete en el trozo recortado → quitado y contado en la nota; recorte imposible → excepción y documento igual) rectángulo 200×300, `OpenToPoint((100,0),(100,150), 20)` → puente de 20 mm en y=0, el borde de arriba sigue cerrado (un solo contorno simple, sin autocruces, área mayor que antes), X está en el borde de arriba; pivote a 20 mm del borde → nota del lote con el aviso; pivote fuera → mensaje.
- [ ] **Step 2-4:** implement, run, commit `0.16: abrir en abanico hasta un punto interior`

### Task 3: Marcas de pliegue y fruncido en la pieza y formato v9

**Files:** Modify `Model/PieceEntity.cs`, `IO/GbcSerializer.cs`, sitios `new PieceEntity(` (como en las pinzas); Test `Model/PleatGatherModelTests.cs`, `IO/GbcPleatGatherTests.cs`

**Interfaces:**
- `public enum PleatKind { Knife, Box, Inverted }` (plano, hueco, encontrado; el cónico es un plano/hueco/encontrado con `DepthEndMm`);
  `public enum PleatReach { EdgeToEdge, ToPoint, Sewn, Floating }`; `public enum PleatSide { TowardFixed, TowardMoved }`;
  `public sealed record Pleat(PleatKind Kind, PleatReach Reach, double DepthMm, double? DepthEndMm, double? SewnMm, PleatSide Side, IReadOnlyList<int> LineIds)`
  (`LineIds`: líneas internas del pliegue en orden a través de la apertura, la primera en el lado fijo; igualdad por valores de la lista).
- `public sealed record Gather(int StartPointId, int EndPointId, double FinalMm, int? TargetLineId, IReadOnlyList<int> BastingLineIds)`.
- `PieceEntity.Pleats`, `PieceEntity.Gathers`, parámetros opcionales finales, `WithPleats`, `WithGathers`; el constructor descarta un pliegue cuyas líneas no sean internas de la pieza y un fruncido cuyos puntos no estén en el contorno (cualquier tramo).
- JSON por pieza: `"pleats": [{"kind": "knife|box|inverted", "reach": "edge|point|sewn|floating", "depth", "depthEnd"?, "sewn"?, "side": "fixed|moved", "lines": [ids]}]`, `"gathers": [{"start", "end", "final", "target"?, "basting": [ids]}]`. Marca rota → se descarta; valor de enum desconocido → archivo no válido.

- [ ] **Step 1: Failing tests:** conservar en `With*`, descartar marcas rotas, igualdad, ida y vuelta, enum desconocido lanza.
- [ ] **Step 2-4:** implement, run, commit `0.16: marcas de pliegue y fruncido`

### Task 4: Plegado en acordeón (generaliza el tejado)

**Files:** Modify `Geometry/SeamOutline.cs`; Test `Geometry/SeamFoldTests.cs` (+ las de `SeamDartTests` siguen pasando)

**Interfaces:**
- `public sealed record SeamFold(int FirstEdgeIndex, int LastEdgeIndex, IReadOnlyList<(Vec2 A, Vec2 B)> FoldLines, Affine2 Close)` y
  `SeamOutline.Build(edges, seams, darts, IReadOnlyList<SeamFold>? folds = null)`. `Affine2`: struct nuevo en
  `Geometry/Affine2.cs` (matriz 2×2 + traslación; `Apply`, `Inverse`, `Reflection(a, b)`, `Rotation(center, rad)`, `Then`).
- Tramos `FirstEdgeIndex..LastEdgeIndex` = lo que queda «dentro» del pliegue (puentes y lo que haya entre ellos en el borde de entrada); `Prev` = tramo anterior, `Next` = siguiente. `Close` lleva el lado de `Next` a su sitio cerrado. Las capas `j = 1..m` (entre `FoldLines[j−1]` y `FoldLines[j]`) se pliegan con `M_j = R_0 ∘ R_1 ∘ … ∘ R_{j−1}` (R_k = reflejo sobre la recta k); **debe** cumplirse `M_m ≈ Close` (si no, sin tejado).
- Algoritmo (generaliza el de la pinza, que es el caso m = 2 con rectas `pata A` y `bisectriz`):

```
L = margen de Prev unido al de Close(Next)         // borde cerrado
B_0 = recta 0;  B_k = M_k(recta k) para k = 1..m−1 // bordes de las capas, ya plegadas, en el marco cerrado
K   = cruce de L con B_0 (prolongación hacia fuera)
cortes c_1..c_{m−1} = cruces de L con B_1..B_{m−1}, recorriendo L desde K hacia el lado de Prev y volviendo (zigzag)
abierto = L hasta K, luego para cada capa j: M_j⁻¹(trozo de L de esa capa, en el sentido que le toca), y Close⁻¹(L desde K)
```
  El de las pinzas pasa a construirse con esto (un `SeamFold` por pinza válida) y sus pruebas no cambian.
- Pliegues: plano = 3 rectas (colocación, doblez interior, doblez exterior); hueco y encontrado = dos pliegues planos que comparten la recta central (dos `SeamFold`, uno hacia cada lado). Con borde de entrada recto y perpendicular a las rectas, el margen sale recto (sin pico).

- [ ] **Step 1: Failing tests:** `SeamDartTests` intactas; pliegue plano en borde recto perpendicular → margen recto (todos los puntos del corte sobre esa zona con la misma y ±1e-6); pliegue plano en borde inclinado 10° → plegando el corte con `M_j` cada trozo cae sobre `L` (±1e-6); `M_m ≠ Close` → sin tejado.
- [ ] **Step 2-4:** implement, run, commit `0.16: plegado en acordeón para el margen`

### Task 5: Pliegue

**Files:** Create `Construction/Pleats.cs`; Modify `PatternDocument.PieceCutLine` (pliegues con tejado); Test `Construction/PleatTests.cs`

**Interfaces:** `public static ICommand Pleats.Create(PatternDocument doc, int pieceId, Vec2 from, Vec2 to, PleatKind kind, PleatReach reach, double depthMm, double? depthEndMm, double? sewnMm, PleatSide side, bool markOnly)`.
- Tela añadida: plano 2·prof, hueco/encontrado 4·prof (en cada extremo, con `depthEndMm` para el cónico).
- `EdgeToEdge`/`Sewn` → `PieceOpen.Open`; `ToPoint` → `PieceOpen.OpenToPoint`; `Floating` o `markOnly` → no abre (Floating exige `markOnly` de hecho: flotante siempre solo marca).
- Líneas internas a fracciones de la apertura (plano 0, ½, 1; hueco/encontrado 0, ¼, ½, ¾, 1), de puente a puente (o de puente al punto final en `ToPoint`); con `markOnly`, a esas fracciones de la tela que ya está, a partir de `from–to`. Piquetes en el borde de entrada en cada línea; `Sewn`: piquete y taladro de 3 mm a `sewnMm` sobre la primera línea; `ToPoint`/`Floating`: taladro en el punto final.
- Errores: profundidad ≤ 0 → «Escribe la profundidad del pliegue (cm).»; `Sewn` sin `sewnMm` o mayor que el largo → «Escribe cuánto va cosido (cm), menos que el largo del pliegue.».

- [ ] **Step 1: Failing tests:** cada tipo en el rectángulo 200×300 (tela añadida, nº de líneas internas, piquetes); cónico 20/10; `ToPoint`; `Sewn` con taladro; `markOnly` no cambia el contorno; margen con tejado en borde inclinado (usa Task 4); `Undo`.
- [ ] **Step 2-4:** implement, run, commit `0.16: pliegues`

### Task 6: Fruncido

**Files:** Create `Construction/Gathers.cs`; Modify `PatternDocument.AnnotationText`; Test `Construction/GatherTests.cs`

**Interfaces:**
- `public static ICommand Gathers.Create(PatternDocument doc, int pieceId, Vec2 start, Vec2 end, double gatheredMm, double? finalMm, int? targetLineId, int? cuts, bool fan, bool basting)`.
- Como lo cuenta el usuario («recoger 40 cm en 25»): `gatheredMm` = A, el largo que tiene que tener el tramo antes
  de fruncir (40); final = B, lo que mide fruncido (25): `finalMm`, o el largo de `targetLineId` (ni uno ni otro →
  «Escribe la medida final o elige la línea donde se cose.»). A ≤ B → «El largo a fruncir tiene que ser mayor que la
  medida final.». T = largo actual del contorno entre `start` y `end` (por el lado más corto). Si A > T se abre la
  pieza `A − T` repartido en `cuts` líneas (vacío = `ceil(T / 50 mm)`), en paralelo (`fan = false`) o en abanico
  con el borde opuesto a 0 (`fan = true`); si A ≤ T solo se marca.
- Decidido con el usuario (2026-12-04): B ≥ A se bloquea (no es un ensanche). La medida final tomada de otra pieza
  **se copia como número** en `FinalMm`; `TargetLineId` solo sirve para el aviso, nunca cambia el fruncido solo.
  Sin tela añadida, la nota del lote lo dice: «Sin tela añadida: el tramo ya mide X cm; solo se han puesto las marcas.»
- Marcas: piquetes en inicio, final y centro; anotación nueva `{fruncido}` → «Fruncir de A a B cm» (comodines `{fruncido_largo}` = A y `{fruncido_final}` = B también); con `basting`, dos líneas internas a 3 y 6 mm del borde dentro del margen.
- `PatternDocument.GatherWarning(PieceEntity, Gather) : string?` → «La línea donde se cose mide X cm y el fruncido termina en B cm.» si difieren > 0,5 mm; null si no hay línea o ya no existe.

- [ ] **Step 1: Failing tests:** borde de 25 cm, A = 40, B = 25 → el tramo pasa a medir 40 (±1e-6) y lleva los piquetes; A ≤ T → solo marca y la nota «Sin tela añadida…»; A ≤ B → error; la medida tomada de una línea queda copiada aunque la línea cambie después (solo aparece el aviso); final tomado de una línea; aviso al cambiar esa línea y sin aviso si se borra; comodines; `Undo`.
- [ ] **Step 2-4:** implement, run, commit `0.16: fruncidos`

### Task 7: Holgura repartida

**Files:** Create `Construction/Ease.cs`; Test `Construction/EaseTests.cs`

**Interfaces:**
- `public sealed record EasePiece(int PieceId, int ReferenceLineId, IReadOnlyList<int> SideLineIds, double? Percent, double? ForcedMm, bool HalfPattern)`;
  `public enum EaseMode { Gradual, Uniform, Span }`;
  `public sealed record EaseShare(int PieceId, double PerSideMm, bool HalfPattern, bool Forced)`;
  `public static IReadOnlyList<EaseShare> Ease.Plan(IReadOnlyList<EasePiece> pieces, double totalMm)`;
  `public static bool Ease.IsHalfPattern(PieceEntity piece)` (tiene una interna `Fold`);
  `public static ICommand Ease.Apply(PatternDocument doc, IReadOnlyList<EasePiece> pieces, double totalMm, EaseMode mode, (Vec2 A, Vec2 B)? span = null)`.
- Reparto: piezas sin `Percent` se reparten a partes iguales lo que no tienen las que sí; `PerSideMm = total × % / 2`; `ForcedMm` sustituye al reparto en esa pieza. Comprobación: Σ(PerSide × costados) = total si no hay forzados.
- Desplazamiento: R = cruce de la línea de referencia con la cadena del costado; dirección = normal hacia fuera en R; `Gradual`: f(s) = ½(1 + cos(π·s/S)) desde R hasta cada extremo (extremos fijos); `Uniform`: f = 1; `Span`: f = 1 entre A y B (proyectados sobre el costado) y 0 fuera. Se mueven todos los puntos de las líneas del costado (salvo f = 0). Un solo deshacer para todas las piezas.
- Errores: total 0, referencia que no corta el costado, costado sin puntos intermedios en `Gradual` → mensajes del diseño.

- [ ] **Step 1: Failing tests:** 8 cm 50/50 → 2 cm por costado en delantero y espalda; 60/40 → 2,4 y 1,6; forzado 1,5 en una; medio patrón detectado; gradual: punto de referencia +20 mm, extremos 0, punto intermedio entre ambos; uniforme; negativo (−4 cm) hacia dentro; `Undo`.
- [ ] **Step 2-4:** implement, run, commit `0.16: holgura repartida`

### Task 8: Pliegues y fruncidos viajan con la pieza

**Files:** como Task 8 de las pinzas. Mover/girar/invertir: ids iguales; desdoblar/espejo: duplicados con ids reflejados (`Side` invertido en la mitad reflejada); cortar: cada mitad lo que le queda; unir: suma. Test `Construction/PleatGatherTravelTests.cs`.
- [ ] **Steps:** tests, implement, run, commit `0.16: pliegues y fruncidos viajan con la pieza`

### Task 9: Herramientas, dibujo y panel (App) y prueba de humo

**Files:** Create `src/GebeCAD.App/Tools/PleatGatherEaseTools.cs`, `MainWindow.SmokeSewing.cs`; Modify catálogo (grupo «Confección»: `pleat` «Pliegue», `gather` «Fruncido», `ease` «Holgura»; nombres cortos ≤ 13), iconos, registro, dibujo (líneas de pliegue de raya corta, flecha de sentido; tramo fruncido ondulado), panel de pieza (pliegues, fruncidos y avisos).
- `PleatTool`: dos clics (borde → borde o interior); campos Profundidad, Profundidad al otro extremo (vacío = igual), Cosido (cm); opciones Tipo (plano/hueco/encontrado como 3 casillas excluyentes), «Solo marcar», «Planchar hacia el otro lado». Vista previa de la apertura (paralela o en abanico) antes del segundo clic.
- `GatherTool`: dos clics en el borde; campos «Largo a fruncir (cm)», «Medida final (cm)», «Cortes (vacío = cada 5 cm)»; opciones «En abanico», «Líneas de hilván»; Mayús+clic en una línea de otra pieza = tomar la medida final de ella.
- `EaseTool`: por cada pieza, clic en la línea de referencia y clic en el costado (y en el otro costado si es entera); campos Total (cm), % de la primera pieza (vacío = a partes iguales); opciones «Uniforme», «Solo en un tramo»; el panel lista «Delantero: +2,0 cm en costado (al doblez)»; botón «Aplicar».
- [ ] **Steps:** prueba de humo primero (un pliegue, un fruncido y una holgura con clics; capturas `pliegue.png`, `fruncido.png`, `holgura.png`), implement, run, commit `0.16: herramientas de pliegue, fruncido y holgura`

### Task 10: Versión 0.16.0

**Files:** `Directory.Build.props` (0.16.0), `CHANGELOG.md` (entrada 0.16.0: pinzas, pliegues, fruncidos, holgura, formato v9, limitaciones), documento maestro (tabla de versiones: Confección hecho en 0.16).
- [ ] **Steps:** editar, run, commit `0.16.0`
