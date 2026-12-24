using System.Windows;
using System.Windows.Controls;
using EyeRest.Contracts;
using EyeRest.Ui;

namespace UiDemo;

/// <summary>Behaviour checks, driven inside this process on an off-screen window. No input is simulated.</summary>
internal static class Checks
{
    public static int Run()
    {
        var failed = 0;
        var c = new FakeController("normal")
        {
            Settings = new AppSettings { Move = new(true, 3600, 100), Eye = new(true, 1230, 50) },
        };
        var w = new MainWindow(c) { Left = -20000, Top = -20000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
        w.Show();
        w.ShowSettings();
        Program.Pump();

        TextBox Box(string start) => Program.Descendants<TextBox>(w).First(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith(start));
        Button Named(string content) => Program.Descendants<Button>(w).First(b => Equals(b.Content, content));
        bool Shows(string text) => Program.Descendants<TextBlock>(w).Any(t => t.IsVisible && t.Text.Contains(text));
        void Check(string name, bool ok)
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}");
            if (!ok) failed++;
        }

        Check("save disabled at start", !Named("Save").IsEnabled);
        Box("Eye break length").Text = "30";
        Check("edit enables save", Named("Save").IsEnabled);
        c.Raise();
        Check("Changed keeps unsaved edit", Box("Eye break length").Text == "30");
        Program.Press(w, "Save");
        Check("saves", c.Settings.Eye.LengthSeconds == 30 && !Named("Save").IsEnabled && Shows("Saved."));
        Check("odd stored values are not altered", c.Settings.Move.LengthSeconds == 100 && c.Settings.Eye.IntervalSeconds == 1230);

        foreach (var bad in new[] { "", "abc", "-5", "1e3", "99999", "12.5" })
        {
            Box("Eye break length").Text = bad;
            Program.Press(w, "Save");
            Check($"'{bad}' is rejected", c.Settings.Eye.LengthSeconds == 30 && Shows("enter a number of seconds"));
        }

        Box("Eye break length").Text = "5";
        Program.Press(w, "Save");
        Check("controller errors are shown", c.Settings.Eye.LengthSeconds == 30 && Shows("10 to 300 seconds"));
        Program.Press(w, "Cancel");
        Check("cancel restores", Box("Eye break length").Text == "30" && !Named("Save").IsEnabled);

        c.Settings = c.Settings with { ChimeEnabled = false };
        c.Raise();
        Check("outside change is picked up when clean", !Named("Save").IsEnabled);

        Program.Press(w, "Reset to defaults");
        Check("reset only fills the form", c.Settings.Eye.LengthSeconds == 30 && Box("Eye break length").Text == "50");
        Program.Press(w, "Save");
        Check("reset then save", c.Settings == new AppSettings());

        Program.Press(w, "Delete all history...");
        Check("delete asks first", !c.Calls.Contains("delete"));
        Program.Press(w, "Delete permanently");
        Check("confirmed delete", c.Calls.Contains("delete"));

        w.ShowDashboard();
        Program.Pump();
        Program.Press(w, "Eye break");
        Program.Press(w, "Pause breaks");
        Program.Descendants<RadioButton>(w).First(r => r.IsVisible && Equals(r.Content, "Move")).IsChecked = true;
        Program.Press(w, "Pause for 1 h");
        Check("start and pause reach the controller", c.Calls.Contains("start Eye") && c.Calls.Contains("pause Move Hour1"));

        w.Close();
        Check("close only hides", !w.IsVisible);
        var before = Shows("12:34");
        c.Advance();
        w.Show();
        Program.Pump();
        Check("refreshes when shown again", before || Shows("12:33"));

        w.AllowClose = true;
        w.Close();
        Console.WriteLine(failed == 0 ? "all passed" : $"{failed} failed");
        return failed;
    }
}
