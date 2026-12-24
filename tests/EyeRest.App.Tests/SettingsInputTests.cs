using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using EyeRest.Ui;

namespace EyeRest.App.Tests;

/// <summary>Builds the control only; no window is created or shown.</summary>
public class SettingsInputTests
{
    [Theory]
    [InlineData("abc")]
    [InlineData("\uFF15\uFF10")] // full-width 50, as an East Asian IME types it
    [InlineData("\u0665\u0660")] // Arabic-Indic 50
    public void Typing_in_a_number_box_never_throws(string text)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var fieldType = typeof(TypeEditor).Assembly.GetType("EyeRest.Ui.Field", true)!;
            var field = Activator.CreateInstance(fieldType, new int[] { 20 }, "s", 1, "10 to 300")!;
            var editor = new TypeEditor();
            typeof(TypeEditor).GetMethod("Configure", hidden)!.Invoke(editor, ["Eye break", "hint", field, field]);
            var box = Find(editor)!;
            try { box.Text = text; }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }

    private static TextBox? Find(object node) => node as TextBox
        ?? (node is DependencyObject d ? LogicalTreeHelper.GetChildren(d).Cast<object>().Select(Find).FirstOrDefault(x => x is not null) : null);
}
