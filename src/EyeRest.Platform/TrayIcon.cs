using System.Drawing;
using System.Windows.Forms;
using EyeRest.Contracts;

namespace EyeRest.Platform;

/// <summary>Notification-area icon and menu (PRD 3.4). Create and use on the UI thread.</summary>
public sealed class TrayIcon : ITrayIcon
{
    private NotifyIcon? _icon;
    private Icon? _image;
    private IAppController? _controller;

    public event Action? OpenRequested;

    public void Start(IAppController controller)
    {
        if (_icon is not null) return;
        _controller = controller;
        _image = EyeIcon.Create(SystemInformation.SmallIconSize.Width);
        _icon = new NotifyIcon { Icon = _image, ContextMenuStrip = BuildMenu(controller) };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenRequested?.Invoke(); };
        controller.Changed += Refresh;
        Refresh();
        _icon.Visible = true;
    }

    public void Dispose()
    {
        if (_controller is not null) _controller.Changed -= Refresh;
        _controller = null;
        if (_icon is null) return;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _icon = null;
        _image?.Dispose();
        _image = null;
    }

    private void Refresh()
    {
        if (_icon is null || _controller is null) return;
        var text = TrayText.Tooltip(_controller.Snapshot);
        if (_icon.Text != text) _icon.Text = text;
    }

    // Built once; state is applied just before it opens, so it never changes under the pointer.
    private ContextMenuStrip BuildMenu(IAppController controller)
    {
        var menu = new ContextMenuStrip();
        var open = Item("Open", () => OpenRequested?.Invoke());
        open.Font = new Font(open.Font, FontStyle.Bold);
        var starts = new[]
        {
            Item("Start eye break", () => controller.StartBreak(BreakType.Eye)),
            Item("Start move break", () => controller.StartBreak(BreakType.Move)),
            Item("Start long break", () => controller.StartBreak(BreakType.Long)),
        };
        var pause = new ToolStripMenuItem("Pause");
        foreach (var (label, kind) in new[]
        {
            ("30 minutes", PauseKind.Minutes30), (TimeText.Duration(TimeSpan.FromHours(1)), PauseKind.Hour1),
            (TimeText.Duration(TimeSpan.FromHours(2)), PauseKind.Hours2),
            ("Rest of today", PauseKind.RestOfToday), ("Until I resume", PauseKind.UntilResumed),
        })
            pause.DropDownItems.Add(Item(label, () => controller.Pause(null, kind)));
        var resume = Item("Resume", () => controller.Resume(null));

        menu.Items.Add(open);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange(starts);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(pause);
        menu.Items.Add(resume);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Quit", controller.Quit));

        void Apply()
        {
            var snapshot = controller.Snapshot;
            var paused = snapshot.Types.Any(t => t.Pause is not null);
            pause.Available = !paused;
            resume.Available = paused;
            foreach (var start in starts) start.Enabled = snapshot.Current is null;
        }

        Apply();
        menu.Opening += (_, _) => Apply();
        return menu;
    }

    private static ToolStripMenuItem Item(string text, Action click) => new(text, null, (_, _) => click());
}
