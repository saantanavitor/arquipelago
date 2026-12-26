using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Arquipelago;

/// <summary>Ferramentas que a busca, os atalhos e o painel do som abrem.</summary>
static class Tools
{
    public static readonly (string name, string sub, string icon, Action go)[] All =
    {
        ("Copiados", "O que você copiou · Ctrl + Alt + V", "\uE8C8", () => Center(new ClipsPanel())),
        ("Copiar texto da tela", "Selecione um pedaço da tela · Ctrl + Alt + T", "\uE8C6", Grab.Start),
        ("Não deixar o PC dormir", "Liga ou desliga", "\uEC32", () => { Awake.On = !Awake.On; Toast.Say(Awake.On ? "O PC não vai dormir" : "O PC volta a dormir sozinho", "\uEC32"); }),
        ("Prateleira de arquivos", "Arquivos que você soltou nas ilhas", "\uE8B7", () => Center(new ShelfPanel())),
        ("Janela: metade esquerda", "Ctrl + Alt + ←", "snap:0:0.5", () => Snap.Do(Snap.Last, "esquerda", .5)),
        ("Janela: metade direita", "Ctrl + Alt + →", "snap:0.5:0.5", () => Snap.Do(Snap.Last, "direita", .5)),
        ("Janela: terço esquerdo", "Encaixa a janela em uso", "snap:0:0.34", () => Snap.Do(Snap.Last, "esquerda", 1 / 3.0)),
        ("Janela: terço do meio", "Encaixa a janela em uso", "snap:0.33:0.34", () => Snap.Do(Snap.Last, "meio", 1 / 3.0)),
        ("Janela: terço direito", "Encaixa a janela em uso", "snap:0.66:0.34", () => Snap.Do(Snap.Last, "direita", 1 / 3.0)),
        ("Janela: maximizar ou voltar", "Ctrl + Alt + Enter", "\uE922", () => Snap.Max(Snap.Last)),
        ("Janela: outra tela", "Ctrl + Alt + Shift + →", "\uE7F4", () => Snap.Other(Snap.Last)),
    };

    // Atalhos registrados no Windows. Nada fica escutando o teclado.
    const int Alt = 1, Ctrl = 2, Shift = 4, Once = 0x4000;
    static readonly (int mod, int key, Action go)[] Keys =
    {
        (Ctrl | Alt, 0x56, () => Center(new ClipsPanel())),
        (Ctrl | Alt, 0x54, Grab.Start),
        (Ctrl | Alt, 0x50, () => { if (Panel.IsOpen("espiar")) Panel.ShutAll(); else if (Peek.Selected() is { } p) Center(new PeekPanel(p)); else Toast.Say("Selecione um arquivo no Explorador antes", "\uE890"); }),
        (Ctrl | Alt, 0x25, () => Snap.Cycle(Snap.Now, "esquerda")),
        (Ctrl | Alt, 0x27, () => Snap.Cycle(Snap.Now, "direita")),
        (Ctrl | Alt, 0x0D, () => Snap.Max(Snap.Now)),
        (Ctrl | Alt | Shift, 0x25, () => Snap.Other(Snap.Now)),
        (Ctrl | Alt | Shift, 0x27, () => Snap.Other(Snap.Now)),
    };
    const int First = 100;
    public static void Register(IntPtr h) { for (int i = 0; i < Keys.Length; i++) Native.RegisterHotKey(h, First + i, Keys[i].mod | Once, Keys[i].key); }
    public static bool Hotkey(int id) { if (id < First || id >= First + Keys.Length) return false; Keys[id - First].go(); return true; }

    /// <summary>Monitor onde está o mouse e a escala dele.</summary>
    public static (IntPtr h, Native.RECT r, double k) Here()
    {
        Native.GetCursorPos(out var c);
        var m = Native.Monitors().OrderByDescending(m => c.X >= m.i.Monitor.Left && c.X < m.i.Monitor.Right && c.Y >= m.i.Monitor.Top && c.Y < m.i.Monitor.Bottom).First();
        Native.GetDpiForMonitor(m.h, 0, out int dpi, out _);
        return (m.h, m.i.Monitor, dpi / 96.0);
    }

    public static void Center(Panel p, double at = .18)
    {
        var (_, r, k) = Here();
        p.Open((r.Left + r.Right) / 2 / k, (r.Top + r.Height * (p is PeekPanel ? .06 : at)) / k, r.Left / k, r.Right / k);
    }
}

/// <summary>Preferências simples, guardadas em opcoes.json.</summary>
static class Prefs
{
    static readonly string FilePath = Path.Combine(Apps.Dir, "opcoes.json");
    static Dictionary<string, bool> all;
    static Dictionary<string, bool> All { get { if (all == null) { try { all = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(FilePath)); } catch { } all ??= new(); } return all; } }
    public static bool Get(string k) => All.GetValueOrDefault(k);
    public static void Set(string k, bool v) { All[k] = v; try { Directory.CreateDirectory(Apps.Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(All)); } catch { } }
}

/// <summary>Impede o PC e a tela de dormirem. Vale até desligar o botão ou fechar o programa.</summary>
static class Awake
{
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint s);
    static bool on;
    public static event Action Changed;
    public static bool On { get => on; set { on = value; SetThreadExecutionState(0x80000000 | (on ? 3u : 0)); Changed?.Invoke(); } }
}

/// <summary>Aviso curto acima das ilhas. Não pega o foco nem o mouse.</summary>
static class Toast
{
    static Window current;
    public static void Say(string text, string icon)
    {
        current?.Close();
        var (_, r, k) = Tools.Here();
        var w = current = new Window
        {
            Title = "Arquipelago aviso", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = null, ShowInTaskbar = false, ShowActivated = false, Topmost = true, IsHitTestVisible = false,
            ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, Content = View(text, icon), Left = r.Left / k, Top = r.Top / k, Opacity = 0,
        };
        w.SourceInitialized += (_, _) => { var h = new WindowInteropHelper(w).Handle; Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80000A0); };
        w.ContentRendered += (_, _) => { w.Left = (r.Left + r.Right) / 2 / k - w.ActualWidth / 2; w.Top = r.Bottom / k - BarView.H - w.ActualHeight; w.Opacity = 1; };
        w.Show();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        t.Tick += (_, _) => { t.Stop(); w.Close(); if (current == w) current = null; };
        t.Start();
    }

    public static UIElement View(string text, string icon)
    {
        var l = Look.Label(text, 13); l.MaxWidth = 460; l.TextTrimming = TextTrimming.CharacterEllipsis; l.Margin = new Thickness(10, 0, 0, 0);
        return new System.Windows.Controls.Border { Child = Look.Row(Look.Glyph(icon, 15, Look.Accent), l), Margin = new Thickness(16, 16, 16, 10), Padding = new Thickness(16, 11, 18, 11), CornerRadius = new CornerRadius(15), Background = Look.B(26, 27, 38, 250), BorderBrush = Look.Line, BorderThickness = new Thickness(1) };
    }
}
