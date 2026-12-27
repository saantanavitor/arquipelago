using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace Arquipelago;

/// <summary>Um app da dock: fixado, aberto, ou os dois.</summary>
sealed class DockApp
{
    public string Key, Name, Launch; // Launch: caminho ou shell:AppsFolder\id
    public bool Pinned;
    public List<IntPtr> Windows = new();
    public BitmapSource Icon;
}

sealed record Entry(string Name, string Id, string Target);

/// <summary>Descobre os apps abertos e fixados.</summary>
sealed class Apps
{
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "arquipelago");
    static readonly string PinFile = Path.Combine(Dir, "dock.json");
    readonly List<Entry> index; // sempre a mesma lista: quem a guardou vê os programas novos
    public IReadOnlyList<Entry> Index => index;
    readonly Dictionary<string, DockApp> known = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<IntPtr, string> keyOf = new();
    List<string> pins;
    readonly bool readOnly;
    /// <summary>Janelas abertas, da frente para trás.</summary>
    public List<IntPtr> Order { get; private set; } = new();

    public Apps(bool readOnly = false)
    {
        this.readOnly = readOnly;
        index = ReadIndex();
        pins = LoadPins();
    }

    // Lista do menu Iniciar: nome, identificador e alvo do atalho.
    static List<Entry> ReadIndex()
    {
        var o = new List<Entry>();
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach (dynamic it in shell.NameSpace("shell:AppsFolder").Items())
            {
                string target = null;
                try { target = it.ExtendedProperty("System.Link.TargetParsingPath") as string; } catch { }
                o.Add(new Entry((string)it.Name, (string)it.Path, target));
            }
        }
        catch { }
        return o;
    }

    List<string> LoadPins()
    {
        try { if (File.Exists(PinFile)) return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(PinFile)); } catch { }
        // Primeira vez: aproveita o que já estava fixado na barra do Windows.
        var o = new List<string>();
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var f in Directory.GetFiles(dir, "*.lnk"))
            {
                string t = sh.CreateShortcut(f).TargetPath;
                if (File.Exists(t)) o.Add(KeyFor(null, t));
            }
        }
        catch { }
        return o.Distinct().ToList();
    }

    void SavePins()
    {
        if (!readOnly) Save(PinFile, JsonSerializer.Serialize(pins, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Grava ao lado e só então troca: se o PC cair no meio, o arquivo antigo continua inteiro.</summary>
    public static void Save(string file, string text)
    {
        string part = file + ".novo";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using (var f = File.Create(part)) { f.Write(System.Text.Encoding.UTF8.GetBytes(text)); f.Flush(true); }
            File.Move(part, file, true);
        }
        catch { try { File.Delete(part); } catch { } }
    }

    /// <summary>Anota um erro. O arquivo não passa de uns 500 KB, mais a cópia anterior.</summary>
    public static void Log(object what, string file = null)
    {
        file ??= Path.Combine(Dir, "erros.log");
        try { if (new FileInfo(file) is { Exists: true, Length: > 500_000 }) File.Move(file, file + ".antigo", true); File.AppendAllText(file, $"{DateTime.Now:s} {what}\n"); } catch { }
    }

    /// <summary>Devolve ao Windows a memória de um trabalho grande que já acabou. Leva uns centésimos de segundo.</summary>
    public static void Tidy() { GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Aggressive, true, true); }

    /// <summary>Programas ou jogos novos entraram na lista.</summary>
    public static event Action Renewed;
    /// <summary>Pede a releitura, no máximo uma por minuto.</summary>
    public static Action Freshen = () => { };
    DateTime renewed = DateTime.UtcNow; bool renewing;
    public void Renew(bool games)
    {
        if (renewing || DateTime.UtcNow - renewed < TimeSpan.FromMinutes(1)) return;
        renewing = true; var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        var t = new Thread(() =>
        {
            List<Entry> fresh = null; bool more = false;
            try { fresh = ReadIndex(); if (games && fresh.Count > 0) { var had = Games.All; Games.Load(fresh); more = !had.SequenceEqual(Games.All); } } catch { }
            ui.BeginInvoke(() => { renewing = false; renewed = DateTime.UtcNow; bool other = Take(fresh); if (more) Games.Tell(); if (other || more) Renewed?.Invoke(); });
        }) { IsBackground = true, Name = "programas" };
        t.SetApartmentState(ApartmentState.STA); t.Start();
    }

    /// <summary>Troca a lista de programas. Falso se nada mudou.</summary>
    public bool Take(List<Entry> fresh)
    {
        if (fresh == null || fresh.Count == 0 || fresh.SequenceEqual(index)) return false;
        index.Clear(); index.AddRange(fresh); Icons.Forget();
        // Cada janela volta a procurar o seu programa; quem estava sem nome e ícone certos é refeito.
        keyOf.Clear(); foreach (var a in known.Values) a.Windows.Clear();
        foreach (var a in known.Values.Where(a => !a.Launch.StartsWith("shell:") && index.Any(e => e.Id.Equals(a.Key, StringComparison.OrdinalIgnoreCase))).ToList()) known.Remove(a.Key);
        return true;
    }

    Entry Find(string id, string exe)
    {
        if (id != null && index.FirstOrDefault(e => e.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } a) return a;
        if (exe == null) return null;
        // Vários atalhos podem apontar para o mesmo programa: vale o que tem o nome dele.
        string file = Path.GetFileNameWithoutExtension(exe), product = null;
        try { product = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch { }
        if (file.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return index.FirstOrDefault(e => e.Id == "Microsoft.Windows.Explorer");
        if (index.Where(e => exe.Equals(e.Target, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.Name.Equals(product, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(e => e.Name.Contains(file, StringComparison.OrdinalIgnoreCase)).FirstOrDefault() is { } b) return b;
        // Programa que abre por um auxiliar: Steam usa steamwebhelper.exe, Discord usa Update.exe.
        return index.Where(e => e.Target != null && e.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(e.Target) is { } d && d.Count(c => c == '\\') >= 2
                && !d.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)
                && exe.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => Path.GetDirectoryName(e.Target).Length)
            .ThenByDescending(e => exe.Contains(e.Name, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
    }

    string KeyFor(string id, string exe) => Find(id, exe)?.Id ?? exe ?? id;

    DockApp Get(string key, string exe)
    {
        if (known.TryGetValue(key, out var a)) return a;
        var e = index.FirstOrDefault(x => x.Id.Equals(key, StringComparison.OrdinalIgnoreCase));
        a = new DockApp
        {
            Key = key,
            Name = e?.Name ?? Path.GetFileNameWithoutExtension(exe ?? key),
            Launch = e != null ? @"shell:AppsFolder\" + e.Id : exe ?? key,
        };
        a.Icon = Icons.Load(a.Launch) ?? Icons.Load(exe) ?? Icons.Load(e?.Target);
        return known[key] = a;
    }

    static bool IsAppWindow(IntPtr h)
    {
        if (!Native.IsWindowVisible(h)) return false;
        int ex = Native.GetWindowLong(h, -20);
        if ((ex & 0x40000) == 0 && ((ex & 0x80) != 0 || Native.GetWindow(h, 4) != IntPtr.Zero || (ex & 0x8000000) != 0)) return false;
        if (Native.DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return false;
        if (Native.Class(h) is "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow") return false;
        return Native.Title(h).Length > 0;
    }

    public List<DockApp> Refresh()
    {
        var open = new List<IntPtr>();
        Native.EnumWindows((h, _) => { if (IsAppWindow(h)) open.Add(h); return true; }, IntPtr.Zero);
        Order = open;
        foreach (var gone in keyOf.Keys.Except(open).ToList()) keyOf.Remove(gone);
        foreach (var a in known.Values) a.Windows.RemoveAll(h => !open.Contains(h));

        var running = new List<DockApp>();
        foreach (var h in open.OrderBy(h => h))
        {
            if (!keyOf.TryGetValue(h, out var key))
            {
                string exe = Native.ExeOf(h), id = Native.AppIdOf(h);
                if (exe == null && id == null) continue;
                keyOf[h] = key = KeyFor(id, exe);
                Get(key, exe);
            }
            var app = known[key];
            if (!app.Windows.Contains(h)) app.Windows.Add(h);
            if (!running.Contains(app)) running.Add(app);
        }
        // Programas fechados há tempo não ficam guardados para sempre.
        if (known.Count > pins.Count + 40) foreach (var a in known.Values.Where(a => !a.Pinned && a.Windows.Count == 0).ToList()) known.Remove(a.Key);
        var list = pins.Select(p => Get(p, File.Exists(p) ? p : null)).ToList();
        foreach (var a in known.Values) a.Pinned = list.Contains(a);
        // Quem abriu primeiro fica primeiro, para os ícones não trocarem de lugar.
        list.AddRange(known.Values.Where(a => !a.Pinned && running.Contains(a)));
        return list;
    }

    public void TogglePin(DockApp a)
    {
        if (!pins.RemoveAll(p => p.Equals(a.Key, StringComparison.OrdinalIgnoreCase)).Equals(0)) { SavePins(); return; }
        pins.Add(a.Key);
        SavePins();
    }
}
