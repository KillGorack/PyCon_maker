using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace IconLibrary.Core;

public sealed class IconItem(string path, string library, string name, string shapes)
{
    public string Path { get; } = path;          // relative to the library root
    public string Library { get; } = library;
    public string Name { get; } = name;
    List<Shape>? _shapes;
    public List<Shape> Shapes => _shapes ??= IconShapes.Deserialize(shapes);
    public object? Drawn;                        // the view's cached geometry
}

public record ScanResult(int Icons, List<string> Skipped);

/// <summary>
/// The icon library: every top-level folder of the root is a library, every SVG under it an icon.
/// The folders are the truth; <c>.cache.db</c> (SQLite) is only an index that a scan rebuilds,
/// so it can be deleted at any time. A <c>tags.json</c> ({"icon-name": ["tag", ...]}) at the top of a
/// library folder adds search tags (Lucide ships one).
/// </summary>
public sealed class Library(string root)
{
    public string Root { get; } = root;
    readonly Dictionary<string, IconItem> _items = [];

    SqliteConnection Open()
    {
        var db = new SqliteConnection($"Data Source={System.IO.Path.Combine(Root, ".cache.db")}");
        db.Open();
        Exec(db, "CREATE TABLE IF NOT EXISTS icons (path TEXT PRIMARY KEY, library TEXT NOT NULL, name TEXT NOT NULL, " +
                 "mtime INTEGER NOT NULL, tags TEXT NOT NULL, shapes TEXT NOT NULL)");
        return db;
    }

    public ScanResult Scan()
    {
        using var db = Open();
        var known = new Dictionary<string, long>();
        using (var cmd = new SqliteCommand("SELECT path, mtime FROM icons", db))
        using (var r = cmd.ExecuteReader())
            while (r.Read()) known[r.GetString(0)] = r.GetInt64(1);

        var skipped = new List<string>();
        var seen = new HashSet<string>();
        Exec(db, "BEGIN");
        foreach (var dir in Directory.GetDirectories(Root).Where(d => !System.IO.Path.GetFileName(d).StartsWith('.')).Order())
        {
            string lib = System.IO.Path.GetFileName(dir);
            var tags = ReadTags(System.IO.Path.Combine(dir, "tags.json"));
            foreach (var file in Directory.EnumerateFiles(dir, "*.svg", SearchOption.AllDirectories))
            {
                string rel = System.IO.Path.GetRelativePath(Root, file).Replace('\\', '/');
                string name = System.IO.Path.GetFileNameWithoutExtension(file);
                long mtime = File.GetLastWriteTimeUtc(file).Ticks;
                string tagText = tags.TryGetValue(name, out var t) ? string.Join(",", t) : "";
                if (known.TryGetValue(rel, out var old) && old == mtime)
                {
                    Exec(db, "UPDATE icons SET tags=$t WHERE path=$p", ("$t", tagText), ("$p", rel));
                    seen.Add(rel);
                    continue;
                }
                string shapes;
                try { shapes = IconShapes.Serialize(IconShapes.Read(File.ReadAllText(file))); }
                catch (Exception e) when (e is FormatException or System.Xml.XmlException or IOException)
                {
                    skipped.Add($"{rel}: {e.Message}");
                    continue;
                }
                Exec(db, "INSERT OR REPLACE INTO icons VALUES ($p, $l, $n, $m, $t, $s)",
                     ("$p", rel), ("$l", lib), ("$n", name), ("$m", mtime), ("$t", tagText), ("$s", shapes));
                seen.Add(rel);
            }
        }
        foreach (var gone in known.Keys.Where(k => !seen.Contains(k)))
            Exec(db, "DELETE FROM icons WHERE path=$p", ("$p", gone));
        Exec(db, "COMMIT");
        _items.Clear();
        return new ScanResult(seen.Count, skipped);
    }

    /// <summary>Library names with their icon counts, in name order.</summary>
    public List<(string Name, int Count)> Libraries()
    {
        using var db = Open();
        using var cmd = new SqliteCommand("SELECT library, COUNT(*) FROM icons GROUP BY library ORDER BY library", db);
        using var r = cmd.ExecuteReader();
        var list = new List<(string, int)>();
        while (r.Read()) list.Add((r.GetString(0), r.GetInt32(1)));
        return list;
    }

    /// <summary>Icons in one library (null = all) whose name or tags contain every word of the search.</summary>
    public List<IconItem> Query(string? library, string search)
    {
        using var db = Open();
        using var cmd = new SqliteCommand { Connection = db };
        var where = new List<string>();
        if (library != null) { where.Add("library = $lib"); cmd.Parameters.AddWithValue("$lib", library); }
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < words.Length; i++)
        {
            where.Add($"(name LIKE $w{i} OR tags LIKE $w{i})");
            cmd.Parameters.AddWithValue($"$w{i}", $"%{words[i]}%");
        }
        cmd.CommandText = "SELECT path, library, name, shapes FROM icons" +
                          (where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : "") + " ORDER BY library, name";
        using var r = cmd.ExecuteReader();
        var list = new List<IconItem>();
        while (r.Read())
        {
            string path = r.GetString(0);
            if (!_items.TryGetValue(path, out var item))
                _items[path] = item = new IconItem(path, r.GetString(1), r.GetString(2), r.GetString(3));
            list.Add(item);
        }
        return list;
    }

    static Dictionary<string, List<string>> ReadTags(string file)
    {
        if (!File.Exists(file)) return [];
        try { return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(file)) ?? []; }
        catch (JsonException) { return []; }
    }

    static void Exec(SqliteConnection db, string sql, params (string, object)[] args)
    {
        using var cmd = new SqliteCommand(sql, db);
        foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v);
        cmd.ExecuteNonQuery();
    }
}
