using System.Text.Json;
using System.Text.RegularExpressions;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Model;
using GebeCAD.Core.Ui;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.IO;

/// <summary>Pieza de un proyecto guardado, con lo que sirve para buscarla.</summary>
public sealed record LibraryPiece(int Id, string Name, string Category, string Description);

/// <summary>
/// Proyecto guardado en la carpeta de patrones. <c>Folder</c>: su carpeta desde la de patrones, con «/» («» si está en ella).
/// <c>Problem</c>: por qué no se puede leer, o null.
/// </summary>
public sealed record LibraryFile(string Path, string Folder, string Name, string Reference, string Description, DateTime Modified, long Bytes,
    IReadOnlyList<LibraryPiece> Pieces, string? Problem);

/// <summary>Proyecto que sale en una búsqueda y las piezas suyas que coinciden (ninguna si lo que coincide es el proyecto).</summary>
public sealed record LibraryHit(LibraryFile File, IReadOnlyList<LibraryPiece> Pieces);

/// <summary>
/// Carpeta de patrones (0.39): los proyectos que hay en ella y en sus carpetas, y buscar entre todos por nombre, referencia, categoría o
/// descripción. Solo lee: lo único que escribe es una carpeta nueva. Nunca sale de la carpeta elegida.
/// </summary>
public sealed class PatternLibrary
{
    private const int MaxDepth = 12;
    private const int MaxFiles = 20_000;

    private static readonly string[] Reserved =
        ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" })];

    private PatternLibrary(string root, IReadOnlyList<string> folders, IReadOnlyList<LibraryFile> files)
    {
        (Root, Folders, Files) = (root, folders, files);
        Categories = [.. files.SelectMany(f => f.Pieces).Select(p => p.Category).Where(c => c.Length > 0)
            .DistinctBy(CommandSearch.Normalize).OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase)];
    }

    public string Root { get; }

    /// <summary>Carpetas, cada una detrás de la que la contiene; la primera es la de patrones («»).</summary>
    public IReadOnlyList<string> Folders { get; }

    public IReadOnlyList<LibraryFile> Files { get; }

    /// <summary>Categorías de pieza que se usan en estos proyectos.</summary>
    public IReadOnlyList<string> Categories { get; }

    // ---------- Leer ----------

    /// <summary>Lee la carpeta. Los archivos que no han cambiado desde <paramref name="known"/> no se vuelven a abrir.</summary>
    public static PatternLibrary Read(string root, PatternLibrary? known = null, CancellationToken stop = default)
    {
        if (!Directory.Exists(root)) throw new ArgumentException($"No se encuentra la carpeta «{root}».");
        root = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root));
        var before = known?.Files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase) ?? [];
        var (folders, files) = (new List<string>(), new List<LibraryFile>());
        Walk(new DirectoryInfo(root), "", 0);
        return new PatternLibrary(root, folders, files);

        void Walk(DirectoryInfo folder, string relative, int depth)
        {
            stop.ThrowIfCancellationRequested();
            folders.Add(relative);
            FileInfo[] projects;
            DirectoryInfo[] inside;
            try
            {
                projects = folder.GetFiles("*.gbc");
                inside = folder.GetDirectories();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return; // una carpeta sin permiso no impide ver las demás
            }
            foreach (var file in projects.Where(f => string.Equals(f.Extension, ".gbc", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                stop.ThrowIfCancellationRequested();
                if (files.Count >= MaxFiles) return;
                files.Add(before.TryGetValue(file.FullName, out var same) && same.Modified == file.LastWriteTimeUtc && same.Bytes == file.Length ? same : Summary(file, relative));
            }
            if (depth >= MaxDepth) return;
            // Los enlaces a otras carpetas no se siguen: podrían dar vueltas o salir de aquí.
            foreach (var next in inside.Where(d => (d.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System)) == 0)
                         .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))
                Walk(next, relative.Length == 0 ? next.Name : $"{relative}/{next.Name}", depth + 1);
        }
    }

    /// <summary>Lo que hace falta para la lista, sin montar el proyecto entero.</summary>
    private static LibraryFile Summary(FileInfo file, string folder)
    {
        LibraryFile Made(string reference, string description, IReadOnlyList<LibraryPiece> pieces, string? problem) =>
            new(file.FullName, folder, System.IO.Path.GetFileNameWithoutExtension(file.Name), reference, description, file.LastWriteTimeUtc, file.Length, pieces, problem);
        try
        {
            if (file.Length > GbcSerializer.MaxBytes) return Made("", "", [], "Es demasiado grande.");
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 16 });
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Number(root, "formatVersion") is not int version) return Made("", "", [], "No es un proyecto de GEBECAD.");
            if (version > GbcSerializer.FormatVersion) return Made("", "", [], "Es de una versión más nueva de GEBECAD.");
            var infos = new Dictionary<int, (string Category, string Description)>();
            foreach (var e in Items(root, "pieceInfos"))
                if (Number(e, "id") is int id) infos[id] = (Text(e, "category"), Text(e, "description"));
            var pieces = new List<LibraryPiece>();
            foreach (var e in Items(root, "pieces"))
                if (Number(e, "id") is int id)
                {
                    var (category, description) = infos.GetValueOrDefault(id, ("", ""));
                    pieces.Add(new LibraryPiece(id, Text(e, "name"), category, description));
                }
            return root.TryGetProperty("model", out var model) ? Made(Text(model, "reference"), Text(model, "description"), pieces, null) : Made("", "", pieces, null);
        }
        catch (JsonException)
        {
            return Made("", "", [], "Está dañado o incompleto.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Made("", "", [], "No se puede leer: puede que lo tenga abierto otro programa.");
        }
    }

    private static int? Number(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private static string Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";

    private static IEnumerable<JsonElement> Items(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];

    // ---------- Buscar ----------

    /// <summary>
    /// Proyectos que tienen todas esas palabras en su nombre, referencia, descripción o carpeta, o en el nombre, la categoría o la descripción de
    /// sus piezas; da igual con mayúsculas o tildes. Con «*» (cualquier texto) o «?» (una letra), tiene que cuadrar entero.
    /// </summary>
    public IReadOnlyList<LibraryHit> Find(string? text, string? folder = null, string? category = null)
    {
        var words = CommandSearch.Normalize(text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Matcher).ToArray();
        var wanted = string.IsNullOrWhiteSpace(category) ? null : CommandSearch.Normalize(category.Trim());
        var hits = new List<LibraryHit>();
        foreach (var file in Files)
        {
            if (!string.IsNullOrEmpty(folder) && file.Folder != folder && !file.Folder.StartsWith(folder + "/", StringComparison.Ordinal)) continue;
            var own = Fields(file.Name, file.Reference, file.Description, file.Folder);
            var pieces = file.Pieces.Where(p => wanted is null || CommandSearch.Normalize(p.Category) == wanted)
                .Select(p => (Piece: p, Fields: Fields(p.Name, p.Category, p.Description))).ToArray();
            if (wanted is not null && pieces.Length == 0) continue;
            if (!words.All(w => w(own) || pieces.Any(p => w(p.Fields)))) continue;
            hits.Add(new LibraryHit(file, words.Length == 0 && wanted is null ? []
                : [.. pieces.Where(p => words.All(w => w(p.Fields) || w(own)) && (wanted is not null || words.Any(w => w(p.Fields)))).Select(p => p.Piece)]));
        }
        return hits;
    }

    private static string[] Fields(params string[] texts) => [.. texts.Select(CommandSearch.Normalize)];

    private static Func<string[], bool> Matcher(string word)
    {
        if (!word.Contains('*') && !word.Contains('?')) return fields => fields.Any(f => f.Contains(word, StringComparison.Ordinal));
        var whole = new Regex("^" + Regex.Escape(word).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Singleline);
        return fields => fields.Any(f => whole.IsMatch(f) || Regex.Split(f, @"[^\p{L}\p{N}]+").Any(w => w.Length > 0 && whole.IsMatch(w)));
    }

    // ---------- Carpetas ----------

    /// <summary>Qué suele ir en las carpetas que se crean dentro de esa: temporada, cliente o marca, y modelo. Más adentro, null.</summary>
    public static string? LevelName(string folder) => (folder.Length == 0 ? 0 : folder.Split('/').Length) switch
    {
        0 => "temporada",
        1 => "cliente o marca",
        2 => "modelo",
        _ => null,
    };

    /// <summary>Ruta de una de las carpetas. No deja salir de la de patrones.</summary>
    public static string FullPath(string root, string folder)
    {
        var top = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root));
        var full = folder.Length == 0 ? top : System.IO.Path.GetFullPath(System.IO.Path.Combine([top, .. folder.Split('/')]));
        return full == top || full.StartsWith(top + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? full : throw new ArgumentException("Esa carpeta no está dentro de la de patrones.");
    }

    public static string? ValidateFolderName(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return "Escribe el nombre de la carpeta.";
        if (name.Length > 80) return "El nombre de la carpeta es demasiado largo (como mucho 80 letras).";
        if (name.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c))) return "El nombre de la carpeta no puede llevar ninguno de estos signos: < > : \" / \\ | ? *";
        if (name.EndsWith('.')) return "El nombre de la carpeta no puede terminar en punto.";
        return Reserved.Contains(name.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase) ? $"Windows no deja llamar «{name}» a una carpeta." : null;
    }

    /// <summary>Crea una carpeta dentro de otra y devuelve la nueva, desde la de patrones.</summary>
    public static string CreateFolder(string root, string parent, string name)
    {
        if (ValidateFolderName(name) is { } error) throw new ArgumentException(error);
        name = name.Trim();
        var inside = FullPath(root, parent);
        if (Directory.Exists(inside) && Directory.EnumerateFileSystemEntries(inside).Any(e => string.Equals(System.IO.Path.GetFileName(e), name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"Ahí ya hay algo que se llama «{name}».");
        Directory.CreateDirectory(System.IO.Path.Combine(inside, name));
        return parent.Length == 0 ? name : $"{parent}/{name}";
    }

    // ---------- Traer piezas ----------

    /// <summary>
    /// Esas piezas de otro proyecto, listas para pegarlas en este. Con <paramref name="prefix"/>, ese texto va delante de su nombre
    /// («313 Delantero»). El otro proyecto no cambia.
    /// </summary>
    public static string Take(PatternDocument source, IReadOnlyCollection<int> pieceIds, string? prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix)) return PieceClipboard.Copy(source, pieceIds);
        var copy = source.CloneForPreview();
        foreach (var piece in pieceIds.Select(copy.FindPiece).OfType<PieceEntity>())
        {
            var name = $"{prefix.Trim()} {piece.Name}";
            new RenamePieceCommand(piece.Id, name.Length > PieceEntity.MaxNameLength ? name[..PieceEntity.MaxNameLength] : name).Do(copy);
        }
        return PieceClipboard.Copy(copy, pieceIds);
    }
}
