using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

public class CommandCatalogTests
{
    private static readonly string[] ToolIds =
    [
        "select", "move", "point", "pointOnLine", "intersection", "line", "curve", "rectangle",
        "parallel", "perpendicular", "piece", "seam", "notch", "grain", "measure", "copyGrade",
        "moveParallel", "moveLine", "rotateLine", "makeParallel", "changeLength", "splitLine", "joinLines",
        "addPoint", "removePoint", "toggleCorner", "reducePoints", "movePoints", "alignPoints", "copyLine", "mirrorLine", "offsetLine",
        "trace", "copyDart", "unfold", "mirrorPiece", "cutPiece", "joinPieces",
        "movePiece", "rotatePiece", "flipPiece", "placePiece", "alignGrain",
        "seamSpan", "biasGrain", "drill", "drillRow", "markPoint", "notchCross", "spreadPoints", "annotation",
        "dart", "transferDart", "adjustDart", "pleat", "gather", "ease", "measurePieces", "measureLines", "curve2", "matchLine", "dartFromMarks", "arc", "matchEdges", "perimeter", "perimeter2", "notchGaps", "compareSeams", "walk",
        "dartCap", "removeDart", "diamondDart", "dartSeries",
        "offsetUneven", "blend", "tangent", "circle", "setRotate", "clipLine", "replaceLine", "roundCorner", "smoothLine", "flattenLine", "lineName", "copyLineNames",
        "seamCorner", "seamView", "seamSwap", "hole", "moveSize", "textOnLine", "sizePiece",
        "dartFullness", "equalDart", "spreadDart", "combineDart", "foldDart",
        "slash", "fullness",
        "pieceSize", "facing", "extractPiece", "foldPiece", "shrinkPiece",
        "foldLine", "foldLines", "foldPoints", "foldEdge", "foldDartView", "foldPleat", "unfoldView", "unfoldKeep",
        "positions", "anchorPiece", "measureAngle", "measureSizes", "sizesView", "alterPoints", "turnGrade", "addGradePoint", "saveRules", "matchGrade", "keepAngle", "parallelGrade", "alongGrade", "contourGrade", "offsetGrade", "pointInfo", "lineInfo", "pieceInfo", "copyPointNumbers", "showInfo",
        "reshapeCurve", "armholeSleeve", "strip", "fusible", "takeMeasure", "baseSleeve", "walkSeveral", "hideLines",
    ];

    [Fact]
    public void Pieza_tiene_hilo_pieza_y_colocar() =>
        Assert.Equal(["Hilo", "Pieza", "Colocar"], CommandCatalog.GroupsOf("Pieza"));

    /// <summary>0.29: las marcas, juntas en su pestaña (antes, el piquete en Crear y el taladro en Pieza).</summary>
    [Fact]
    public void Marcas_tiene_piquetes_taladros_puntos_y_texto()
    {
        Assert.Equal(["Piquetes", "Taladros", "Puntos", "Texto"], CommandCatalog.GroupsOf("Marcas"));
        Assert.Equal(["notch", "notchCross", "notchTable", "drill", "drillRow", "markPoint", "spreadPoints", "annotation", "textOnLine", "phrases"],
            CommandCatalog.All.Where(c => c.Tab == "Marcas").Select(c => c.Id));
    }

    /// <summary>0.30: las herramientas de línea que faltaban, en su pestaña.</summary>
    [Fact]
    public void Lineas_tiene_las_herramientas_nuevas()
    {
        Assert.Equal(["Dibujar", "Contorno", "Forma", "Nombres"], CommandCatalog.GroupsOf("Líneas"));
        Assert.Equal(["offsetUneven", "blend", "tangent", "circle", "setRotate", "clipLine", "replaceLine", "roundCorner", "smoothLine", "flattenLine", "lineName", "copyLineNames"],
            CommandCatalog.All.Where(c => c.Tab == "Líneas").Select(c => c.Id));
    }

    /// <summary>0.40: el costo, con el modelo y la orden.</summary>
    [Fact]
    public void Costo_esta_con_el_modelo_y_la_orden()
    {
        Assert.Equal("Tallas › Modelo y orden", MenuLayout.PlaceOf(MenuStyle.Tabs, "costs"));
        Assert.Contains(CommandSearch.Find("precio"), c => c.Id == "costs");
        Assert.Contains(CommandSearch.Find("consumo"), c => c.Id == "costs");
    }

    /// <summary>0.39: la carpeta de los patrones, junto a Abrir.</summary>
    [Fact]
    public void Mis_patrones_esta_en_archivo()
    {
        var ids = CommandCatalog.All.Where(c => c.Tab == "Archivo").Select(c => c.Id).ToList();
        Assert.Equal(ids.IndexOf("open") + 1, ids.IndexOf("library"));
        Assert.Contains(CommandSearch.Find("carpetas"), c => c.Id == "library");
    }

    /// <summary>0.38: lo de ver una pieza plegada, junto, en el menú Pieza de las dos formas.</summary>
    [Fact]
    public void Plegar_esta_junto()
    {
        string[] all = ["foldLine", "foldLines", "foldPoints", "foldEdge", "foldDartView", "foldPleat", "unfoldView", "unfoldKeep"];
        Assert.Equal(all, CommandCatalog.All.Where(c => c.Tab == "Plegar").Select(c => c.Id));
        foreach (var style in Enum.GetValues<MenuStyle>())
            Assert.All(all, id => Assert.Equal("Pieza › Plegar para ver", MenuLayout.PlaceOf(style, id)));
    }

    /// <summary>0.31: todo lo del margen, junto.</summary>
    [Fact]
    public void Costuras_tiene_margen_esquinas_y_tabla() =>
        Assert.Equal(["seam", "seamSpan", "seamTable", "hole", "seamCorner", "seamSwap", "seamView"],
            CommandCatalog.All.Where(c => c.Tab == "Costuras").Select(c => c.Id));

    [Fact]
    public void Confeccion_tiene_pinzas_y_pliegues() =>
        Assert.Equal(["Pinzas", "Cambiar pinzas", "Pliegues y holgura", "Varias piezas", "Piezas que se cosen"], CommandCatalog.GroupsOf("Confección"));

    [Fact]
    public void Ninguna_pestana_esta_abarrotada()
    {
        // 0.26 nota 3: Avanzado tenía 28 botones en una fila. Ninguna pestaña pasa de 24 ni ningún grupo de 9.
        // (Lo que ocupa de verdad la cinta lo mira MenuLayoutTests.)
        // Archivo no es una fila de la cinta: abre su propio panel.
        foreach (var tab in CommandCatalog.Tabs.Where(t => t != "Archivo"))
        {
            Assert.True(CommandCatalog.All.Count(c => c.Tab == tab) <= 24, $"{tab}: demasiados botones");
            foreach (var g in CommandCatalog.GroupsOf(tab))
                Assert.True(CommandCatalog.All.Count(c => c.Tab == tab && c.Group == g) <= 9, $"{tab} › {g}: demasiados botones");
        }
    }

    [Fact]
    public void Todos_los_comandos_tienen_icono() =>
        Assert.All(CommandCatalog.All, c => Assert.False(string.IsNullOrWhiteSpace(c.Icon), c.Id));

    [Theory]
    [InlineData("dart", "Pinzas")]
    [InlineData("transferDart", "Cambiar pinzas")]
    [InlineData("adjustDart", "Cambiar pinzas")]
    [InlineData("dartFromMarks", "Pinzas")]
    [InlineData("dartCap", "Cambiar pinzas")]
    [InlineData("removeDart", "Cambiar pinzas")]
    [InlineData("diamondDart", "Pinzas")]
    [InlineData("dartSeries", "Pinzas")]
    [InlineData("dartFullness", "Pinzas")]
    [InlineData("equalDart", "Cambiar pinzas")]
    [InlineData("spreadDart", "Cambiar pinzas")]
    [InlineData("combineDart", "Cambiar pinzas")]
    [InlineData("foldDart", "Cambiar pinzas")]
    [InlineData("pleat", "Pliegues y holgura")]
    [InlineData("gather", "Pliegues y holgura")]
    [InlineData("ease", "Pliegues y holgura")]
    [InlineData("slash", "Pliegues y holgura")]
    [InlineData("fullness", "Pliegues y holgura")]
    public void Pinzas_en_confeccion(string id, string group)
    {
        var c = CommandCatalog.Find(id)!;
        Assert.Equal(("Confección", group, UiCommandKind.Tool), (c.Tab, c.Group, c.Kind));
        Assert.False(string.IsNullOrWhiteSpace(c.Description));
    }

    [Theory]
    [InlineData("moveParallel", "Modificar", "Líneas")]
    [InlineData("moveLine", "Modificar", "Líneas")]
    [InlineData("rotateLine", "Modificar", "Líneas")]
    [InlineData("makeParallel", "Modificar", "Líneas")]
    [InlineData("changeLength", "Modificar", "Líneas")]
    [InlineData("splitLine", "Modificar", "Líneas")]
    [InlineData("joinLines", "Modificar", "Líneas")]
    [InlineData("addPoint", "Modificar", "Curva")]
    [InlineData("removePoint", "Modificar", "Curva")]
    [InlineData("toggleCorner", "Modificar", "Curva")]
    [InlineData("reducePoints", "Modificar", "Curva")]
    [InlineData("move", "Modificar", "Puntos")]
    [InlineData("movePoints", "Modificar", "Puntos")]
    [InlineData("alignPoints", "Modificar", "Puntos")]
    [InlineData("copyLine", "Crear", "Línea")]
    [InlineData("mirrorLine", "Crear", "Línea")]
    [InlineData("offsetLine", "Crear", "Línea")]
    public void Comandos_de_modificar_en_su_sitio(string id, string tab, string group)
    {
        var c = CommandCatalog.Find(id)!;
        Assert.Equal(tab, c.Tab);
        Assert.Equal(group, c.Group);
        Assert.Equal(UiCommandKind.Tool, c.Kind);
        Assert.False(string.IsNullOrWhiteSpace(c.Description));
    }

    [Fact]
    public void Modificar_tiene_lineas_curva_y_puntos() =>
        Assert.Equal(["Líneas", "Curva", "Puntos"], CommandCatalog.GroupsOf("Modificar"));

    [Theory]
    [InlineData("rectangle", "Mayús+F6")]
    [InlineData("line", "Alt+7")]
    [InlineData("curve", "Alt+8")]
    [InlineData("parallel", "Ctrl+F4")]
    [InlineData("joinLines", "Ctrl+F9")]
    public void Teclas_de_AccuMark(string id, string key) => Assert.Equal(key, CommandCatalog.Find(id)!.AltKey);

    [Fact]
    public void Buscar_pa_no_saca_curva() => Assert.DoesNotContain(CommandSearch.Find("pa"), c => c.Id == "curve");

    [Fact]
    public void Buscar_unir_saca_primero_unir_lineas() => Assert.Equal("joinLines", CommandSearch.Find("unir")[0].Id);

    [Fact]
    public void Ids_AreUnique() =>
        Assert.Equal(CommandCatalog.All.Count, CommandCatalog.All.Select(c => c.Id).Distinct().Count());

    [Fact]
    public void Keys_AreUnique()
    {
        var keys = CommandCatalog.All.Where(c => c.Key is not null).Select(c => c.Key!.ToUpperInvariant())
            .Concat(CommandCatalog.All.Where(c => c.AltKey is not null).Select(c => c.AltKey!.ToUpperInvariant())).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void EveryCommand_HasKnownTabAndGroup()
    {
        foreach (var c in CommandCatalog.All)
        {
            Assert.Contains(c.Tab, CommandCatalog.Tabs);
            Assert.False(string.IsNullOrWhiteSpace(c.Name), c.Id);
            if (c.Tab == "Archivo") Assert.Equal("", c.Group);
            else Assert.False(string.IsNullOrWhiteSpace(c.Group), c.Id);
        }
    }

    [Fact]
    public void Tabs_AreTheAgreedOnes() =>
        Assert.Equal(["Archivo", "Crear", "Editar", "Modificar", "Líneas", "Marcas", "Pieza", "Plegar", "Costuras", "Confección", "Verificar", "Escalado", "Producción", "Ver", "Ajustes"], CommandCatalog.Tabs);

    [Fact]
    public void Rectangle_IsM_And_Move_IsX()
    {
        Assert.Equal("M", CommandCatalog.Find("rectangle")!.Key);
        Assert.Equal("X", CommandCatalog.Find("move")!.Key);
    }

    [Fact]
    public void NoCommand_UsesF2OrF10OrR() =>
        Assert.DoesNotContain(CommandCatalog.All, c => c.Key is "F2" or "F10" or "R");

    [Fact]
    public void ToolIds_MatchTheToolsOfTheWindow()
    {
        Assert.Equal(ToolIds.OrderBy(x => x), CommandCatalog.All.Where(c => c.Kind == UiCommandKind.Tool).Select(c => c.Id).OrderBy(x => x));
    }

    [Fact]
    public void GroupsOf_KeepCatalogOrder() =>
        Assert.Equal(["Punto", "Línea", "Pieza"], CommandCatalog.GroupsOf("Crear"));

    [Fact]
    public void Search_IgnoresCaseAndAccents() => Assert.Equal("line", CommandSearch.Find("linea")[0].Id);

    [Fact]
    public void Search_PrefersNameStart() => Assert.Equal("parallel", CommandSearch.Find("pa")[0].Id);

    [Fact]
    public void Search_FindsByKeyword() => Assert.Contains(CommandSearch.Find("costura"), c => c.Id == "seam");

    [Fact]
    public void Search_Empty_ReturnsFirstN() => Assert.Equal(10, CommandSearch.Find("").Count);

    [Fact]
    public void Search_Nothing_ReturnsEmpty() => Assert.Empty(CommandSearch.Find("zzzz"));

    [Fact]
    public void DefaultQuickBar_OnlyKnownTools()
    {
        Assert.Equal(ToolIds.Take(16), CommandCatalog.DefaultQuickBar);
        Assert.All(CommandCatalog.DefaultQuickBar, id => Assert.Equal(UiCommandKind.Tool, CommandCatalog.Find(id)!.Kind));
    }

    [Fact]
    public void ShortNames_FitTheQuickBar()
    {
        Assert.All(CommandCatalog.All, c => Assert.InRange(CommandCatalog.ShortName(c.Id).Length, 1, 13));
        Assert.Equal("Margen", CommandCatalog.ShortName("seam"));
        Assert.Equal("Seleccionar", CommandCatalog.ShortName("select"));
    }

    [Fact]
    public void QuickBarLabels_FitInTwoLinesWithoutCutting()
    {
        // #28: el rótulo de la barra rápida no se corta con «…»: como mucho dos renglones de 11 letras.
        Assert.All(CommandCatalog.All, c =>
        {
            var lines = CommandCatalog.QuickBarLines(c.Id);
            Assert.InRange(lines.Count, 1, 2);
            Assert.All(lines, l => Assert.InRange(l.Length, 1, CommandCatalog.QuickBarLineLength));
            Assert.Equal(CommandCatalog.ShortName(c.Id), string.Join(" ", lines));
        });
        Assert.Equal(["Guardar", "como"], CommandCatalog.QuickBarLines("saveAs"));
        Assert.Equal(["Margen", "tramo"], CommandCatalog.QuickBarLines("seamSpan"));
        Assert.Equal(["Seleccionar"], CommandCatalog.QuickBarLines("select"));
        Assert.Equal(["Ajustar", "pinza"], CommandCatalog.QuickBarLines("adjustDart"));
    }
}
