using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Markers;

/// <summary>
/// Otro modelo que se corta en nuestras marcadas (0.51), como los de la orden de AccuMark: el pantalón de una chaqueta, por ejemplo. Va una copia de su
/// patrón, con sus tallas y sus tejidos; si su proyecto cambia, se vuelve a leer con <see cref="MarkerModels.Refreshed"/>. No se toca nunca.
/// </summary>
/// <param name="Number">Su número en este proyecto, desde 1. El 0 es el nuestro.</param>
/// <param name="Path">De qué archivo salió.</param>
/// <param name="Quantities">Prendas de cada talla suya con las que empieza una marcada.</param>
/// <param name="Fabrics">Con qué tejido nuestro se corta cada uno de los suyos. En blanco: no se corta aquí.</param>
public sealed record GuestModel(int Number, string Name, string Path, PatternDocument Doc, IReadOnlyList<int> Quantities, IReadOnlyDictionary<string, string> Fabrics)
{
    /// <summary>Las piezas de los modelos añadidos se numeran detrás de las nuestras: el 1.º, desde diez millones; el 2.º, desde veinte…</summary>
    public const int Step = 10_000_000;

    public const int MaxCount = 99;
    public const int MaxNameLength = 80;

    /// <summary>En cuál de sus variantes viene (0.52); 0, la de siempre.</summary>
    public int Variant { get; init; }

    /// <summary>Número en la marcada de una pieza suya.</summary>
    public int IdOf(int pieceId) => Number * Step + pieceId;
}

/// <summary>Las marcadas, la que se ve y los modelos añadidos: lo que cambia de una vez y se deshace de una vez.</summary>
public readonly record struct MarkerSet(IReadOnlyList<Marker> All, MarkerKey? Shown, IReadOnlyList<GuestModel> Guests);

/// <summary>Un modelo de los que lleva la marcada: el nuestro (número 0), otra variante del nuestro (0.52) o uno añadido.</summary>
public readonly record struct MarkerModel(int Number, string Name, PatternDocument Doc)
{
    /// <summary>Variante de su modelo.</summary>
    public int Variant { get; init; }

    /// <summary>¿Es de nuestro patrón?</summary>
    public bool IsOurs => MarkerBook.IsOurLine(Number);

    public int IdOf(int pieceId) => Number * GuestModel.Step + pieceId;
}

/// <summary>De dónde salen las piezas de la marcada: de nuestro patrón y de los modelos añadidos, cada una con las tallas y los datos de su modelo.</summary>
public readonly struct MarkerBook(PatternDocument doc)
{
    public static int ModelOf(int pieceId) => pieceId / GuestModel.Step;

    /// <summary>Con qué número van en la marcada las variantes de nuestro modelo: la 0, con el 0; las demás, detrás de los modelos añadidos.</summary>
    public static int LineOfVariant(int variant) => variant == 0 ? 0 : GuestModel.MaxCount + 1 + variant;

    /// <summary>¿Es de nuestro patrón lo que va con ese número de modelo?</summary>
    public static bool IsOurLine(int number) => number is 0 or > GuestModel.MaxCount;

    /// <summary>¿Es de nuestro patrón la pieza?</summary>
    public static bool IsOurs(int pieceId) => IsOurLine(ModelOf(pieceId));

    private static int VariantOfLine(int number) => number == 0 ? 0 : number - GuestModel.MaxCount - 1;

    public static int ModelOf(MarkerInstance instance) => ModelOf(instance.PieceId);

    /// <summary>Qué color le toca: el de su talla, corrido en cada modelo para que no se confundan.</summary>
    public static int ColorOf(MarkerInstance instance) => instance.SizeIndex + 3 * ModelOf(instance);

    public IEnumerable<MarkerModel> Models
    {
        get
        {
            var own = doc;
            var reference = own.Model.Reference.Trim();
            var ours = own.Model.Variants.Count == 0 ? [new MarkerModel(0, NameOf(own, "Este patrón"), own)]
                : own.Model.Variants.Select(v => new MarkerModel(LineOfVariant(v.Number), reference.Length > 0 ? $"{reference}, {v.Name}" : v.Name, own) { Variant = v.Number });
            return ours.Concat(own.Guests.Select(g => new MarkerModel(g.Number, g.Name, g.Doc) { Variant = g.Variant }));
        }
    }

    /// <summary>Variante de su modelo con la que va la pieza.</summary>
    public int VariantOf(int pieceId)
    {
        var number = ModelOf(pieceId);
        return IsOurLine(number) ? VariantOfLine(number) : doc.Guests.FirstOrDefault(g => g.Number == number)?.Variant ?? 0;
    }

    /// <summary>¿La lleva su variante?</summary>
    public bool Carries(int pieceId)
    {
        var (own, id) = Of(pieceId);
        return own.Model.Carries(id, VariantOf(pieceId));
    }

    internal static string NameOf(PatternDocument d, string otherwise) => d.Model.Reference.Trim() is { Length: > 0 } reference ? reference : otherwise;

    /// <summary>El patrón del que es la pieza y su número en él. Si su modelo ya no está, el nuestro y un número que no existe.</summary>
    public (PatternDocument Doc, int Id) Of(int pieceId)
    {
        if (pieceId < GuestModel.Step) return (doc, pieceId);
        var number = ModelOf(pieceId);
        if (IsOurLine(number)) return (doc, doc.Model.VariantOf(VariantOfLine(number)) is null ? 0 : pieceId % GuestModel.Step);
        foreach (var g in doc.Guests)
            if (g.Number == number) return (g.Doc, pieceId % GuestModel.Step);
        return (doc, 0);
    }

    public PieceEntity? FindPiece(int pieceId)
    {
        var (own, id) = Of(pieceId);
        return own.FindPiece(id);
    }

    public PieceEntity PieceOf(int pieceId) => FindPiece(pieceId) ?? throw new ArgumentException("La pieza ya no existe.");

    public PieceCut? CutOf(int pieceId)
    {
        var (own, id) = Of(pieceId);
        return own.Model.CutOf(id, VariantOf(pieceId));
    }

    public PieceInfo InfoOf(int pieceId)
    {
        var (own, id) = Of(pieceId);
        return own.InfoOfPiece(id);
    }

    /// <summary>Las tallas de su modelo.</summary>
    public SizeTable SizesOf(int pieceId) => Of(pieceId).Doc.CutSizes;

    public string SizeName(MarkerInstance instance) => SizesOf(instance.PieceId).Names[instance.SizeIndex];

    /// <summary>¿Siguen existiendo la pieza y la talla?</summary>
    public bool Exists(MarkerInstance instance) => FindPiece(instance.PieceId) is not null && instance.SizeIndex < SizesOf(instance.PieceId).Count;

    /// <summary>El patrón de su modelo en su talla, con sus retoques, y la pieza en él.</summary>
    public (PatternDocument Doc, PieceEntity Piece) Sized(Placement p) => Sized(p.Instance, p.Retouch);

    public (PatternDocument Doc, PieceEntity Piece) Sized(MarkerInstance instance, PieceRetouch? retouch = null)
    {
        var (own, id) = Of(instance.PieceId);
        var sized = own.ForSize(instance.SizeIndex, retouch).Whole;
        return (sized, sized.FindPiece(id) ?? throw new ArgumentException("La pieza ya no existe."));
    }

    /// <summary>De qué tejido nuestro se corta la pieza; en blanco, de ninguno. Las que no lo dicen van con el primero, para no olvidarlas.</summary>
    public string FabricOf(int pieceId)
    {
        var (own, id) = Of(pieceId);
        if (!own.Model.Carries(id, VariantOf(pieceId))) return "";
        var theirs = own.Model.CutOf(id, VariantOf(pieceId))?.Fabric ?? Costing.FabricsOf(own)[0].Name;
        if (ReferenceEquals(own, doc)) return theirs;
        var guest = doc.Guests.First(g => g.Number == ModelOf(pieceId));
        var here = guest.Fabrics.GetValueOrDefault(theirs) ?? "";
        return here.Length == 0 || doc.MarkerFabrics.Contains(here) ? here : doc.MarkerFabrics[0];
    }
}
