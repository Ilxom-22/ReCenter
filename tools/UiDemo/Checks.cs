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
        Check("saves", c.Settings.Eye.LengthSeconds == 30 && !Named("Save").IsEnabled && Shows("Settings saved."));
        Check("success toast offers dismiss", Named("Dismiss").IsVisible);
        Program.Press(w, "Dismiss");
        Check("toast can be dismissed", !Shows("Settings saved."));
        Check("odd stored values are not altered", c.Settings.Move.LengthSeconds == 100 && c.Settings.Eye.IntervalSeconds == 1230);

        foreach (var bad in new[] { "", "abc", "-5", "1e3", "99999", "12.5" })
        {
            Box("Eye break length").Text = bad;
            Program.Press(w, "Save");
            Check($"'{bad}' is rejected", c.Settings.Eye.LengthSeconds == 30 && Shows("enter a number of seconds"));
        }

        Box("Eye break length").Text = "5";
        Program.Press(w, "Save");
        Check("controller errors are shown", c.Settings.Eye.LengthSeconds == 30 && Shows("10 to 300 seconds") && Shows("Settings were not saved."));
        Program.Press(w, "Cancel");
        Check("cancel restores", Box("Eye break length").Text == "30" && !Named("Save").IsEnabled);

        TextBox interval = Box("Long break interval");
        bool Label(string unit) => Shows($"{unit}  (30 min to 8:00 h)");
        RadioButton Chip(string name) => Program.Descendants<RadioButton>(w)
            .First(r => System.Windows.Automation.AutomationProperties.GetName(r) == name);
        Check("an hour or more is shown as h:mm",
            interval.Text == "2:30" && Label("h") && Equals(Chip("Long break interval 2 hours 30 minutes").Content, "2:30 h"));
        interval.Text = "200";
        Program.Pump();
        Check("plain minutes keep the min label", Label("min"));
        Program.Press(w, "Save");
        Check("plain minutes are saved and shown as h:mm", c.Settings.Long.IntervalSeconds == 12000 && interval.Text == "3:20" && Label("h"));
        interval.Text = "2:15";
        Program.Press(w, "Save");
        Check("h:mm is saved", c.Settings.Long.IntervalSeconds == 8100);
        foreach (var bad in new[] { "2:75", "2:5", ":30", "1:00:00" })
        {
            interval.Text = bad;
            Program.Press(w, "Save");
            Check($"'{bad}' is rejected", c.Settings.Long.IntervalSeconds == 8100 && Shows("minutes 00 to 59"));
        }
        interval.Text = "8:01";
        Program.Press(w, "Save");
        Check("out of range h:mm is explained", c.Settings.Long.IntervalSeconds == 8100 && Shows("30 min to 8:00 h."));
        Program.Press(w, "Cancel");
        c.Settings = c.Settings with { Move = new(true, 3630, 300) };
        c.Raise();
        Program.Pump();
        Check("extra seconds survive an untouched box",
            Box("Move break interval").Text == "1:00" && !Named("Save").IsEnabled && Chip("Move break interval 1 hour").IsChecked == false);
        Chip("Move break interval 1 hour").IsChecked = true;
        Program.Press(w, "Save");
        Check("choosing the preset then replaces them", c.Settings.Move.IntervalSeconds == 3600);

        c.Settings = c.Settings with { ChimeEnabled = false };
        c.Raise();
        Check("outside change is picked up when clean", !Named("Save").IsEnabled);

        Program.Press(w, "Reset to defaults");
        Check("reset only fills the form", c.Settings.Eye.LengthSeconds == 30 && Box("Eye break length").Text == "50");
        Program.Press(w, "Save");
        Check("reset then save", c.Settings == new AppSettings());
        foreach (var name in new[] { "In calls and meetings", "While recording the screen", "In full-screen apps" })
            Program.Descendants<CheckBox>(w).First(b => Equals(b.Content, name)).IsChecked = false;
        Program.Press(w, "Save");
        Check("smart mode switches are saved", c.Settings is { HoldDuringCalls: false, HoldDuringRecording: false, HoldInFullScreen: false });

        Program.Press(w, "Add an app...");
        Program.Press(w, "Add my_app");
        Program.Press(w, "Add Blender");
        Check("an added app leaves the choices", !Program.Descendants<Button>(w).Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Add Blender"));
        Program.Press(w, "Save");
        Check("chosen apps are saved", c.Settings.HoldForApps.SequenceEqual([new("my_app", "my_app"), new("blender", "Blender")]) && !Named("Save").IsEnabled);
        Program.Press(w, "Remove my_app");
        Check("removing enables save and leaves the saved list alone", Named("Save").IsEnabled && c.Settings.HoldForApps.Count == 2);
        Program.Press(w, "Cancel");
        Program.Press(w, "Remove my_app");
        Program.Press(w, "Save");
        Check("removed app is saved", c.Settings.HoldForApps.Single().Process == "blender");

        Program.Press(w, "Delete all history...");
        Check("delete asks first", !c.Calls.Contains("delete"));
        Program.Press(w, "Delete permanently");
        Check("confirmed delete", c.Calls.Contains("delete"));

        w.ShowDashboard();
        Program.Pump();
        Program.Press(w, "Eye break");
        Program.Press(w, "Pause breaks");
        Program.Descendants<RadioButton>(w).First(r => r.IsVisible && Equals(r.Content, "Move")).IsChecked = true;
        Program.Press(w, "Pause for 1 hour");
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
