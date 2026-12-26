using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace VectoNotch
{
    /// <summary>One plain text note, saved automatically next to the settings.</summary>
    internal sealed class NotesPage : NotchPage
    {
        static readonly string FilePath = Path.Combine(Settings.Folder, "notes.txt");
        readonly TextBox box = new TextBox
        {
            AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, Padding = new Thickness(16, 13, 10, 13),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        bool dirty;

        public NotesPage()
        {
            Body = 250;
            AutomationProperties.SetName(box, "Notes");
            var hint = Ui.Text("Write anything. It saves by itself.", 13.5, Theme.Faint, false);
            hint.VerticalAlignment = VerticalAlignment.Top;
            hint.Margin = new Thickness(18, 13, 0, 0);
            hint.IsHitTestVisible = false;
            try { if (File.Exists(FilePath)) box.Text = File.ReadAllText(FilePath); } catch (Exception ex) { Log.Write(ex); }
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.TextChanged += delegate
            {
                hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
                dirty = true;
                save.Stop();
                save.Start();
            };
            save.Tick += delegate { Save(); };
            var g = new Grid();
            g.Children.Add(hint);
            g.Children.Add(box);
            var card = Ui.Card(g, 0);
            card.PreviewMouseLeftButtonDown += delegate { App.Window.BeginTyping(box); };
            Children.Add(card);
        }

        public override void Hidden() { Save(); }

        void Save()
        {
            save.Stop();
            if (!dirty) return;
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                File.WriteAllText(FilePath, box.Text);
                dirty = false;
            }
            catch (Exception ex) { Log.Write(ex); }
        }
    }
}
