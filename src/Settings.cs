using System;
using System.IO;
using System.Windows.Forms;

namespace MultiClipboard
{
    internal sealed class Hotkey
    {
        public readonly string Label;
        public readonly uint Modifiers;
        public readonly Keys Key;
        private Hotkey(string label, uint modifiers, Keys key)
        {
            Label = label;
            Modifiers = modifiers;
            Key = key;
        }

        public static readonly Hotkey[] Choices = {
            new Hotkey("Ctrl + Alt + Space", Native.MOD_CONTROL | Native.MOD_ALT, Keys.Space),
            new Hotkey("Ctrl + Alt + Insert", Native.MOD_CONTROL | Native.MOD_ALT, Keys.Insert),
            new Hotkey("Ctrl + Alt + F11", Native.MOD_CONTROL | Native.MOD_ALT, Keys.F11),
            new Hotkey("Ctrl + Shift + F11", Native.MOD_CONTROL | Native.MOD_SHIFT, Keys.F11)
        };

        public bool ModifiersHeld
        {
            get
            {
                return ((Modifiers & Native.MOD_CONTROL) == 0 || Native.IsDown(0x11)) &&
                       ((Modifiers & Native.MOD_ALT) == 0 || Native.IsDown(0x12)) &&
                       ((Modifiers & Native.MOD_SHIFT) == 0 || Native.IsDown(0x10));
            }
        }
        public override string ToString() { return Label; }
    }

    internal sealed class Settings
    {
        public const int DefaultCapacity = 10, MaxCapacity = 200;
        public int Capacity = DefaultCapacity;
        public int HotkeyIndex = 0;
        private static string ConfigPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MultiClipboard", "settings.ini");
            }
        }

        public static Settings Load()
        {
            Settings settings = new Settings();
            try
            {
                if (!File.Exists(ConfigPath)) return settings;
                foreach (string line in File.ReadAllLines(ConfigPath))
                {
                    string[] parts = line.Split(new char[] { '=' }, 2);
                    if (parts.Length != 2) continue;
                    int value;
                    if (!Int32.TryParse(parts[1].Trim(), out value)) continue;
                    switch (parts[0].Trim().ToLowerInvariant())
                    {
                        case "capacity":
                            if (value >= 1 && value <= MaxCapacity) settings.Capacity = value;
                            break;
                        case "hotkey":
                            if (value >= 0 && value < Hotkey.Choices.Length) settings.HotkeyIndex = value;
                            break;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return settings;
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
            File.WriteAllText(ConfigPath, "capacity=" + Capacity + Environment.NewLine + "hotkey=" + HotkeyIndex + Environment.NewLine);
        }
    }

    internal sealed class SettingsForm : Form
    {
        private readonly NumericUpDown capacity;
        private readonly ComboBox hotkey;
        private readonly Label error;
        private readonly Func<int, int, string> apply;

        public SettingsForm(Settings settings, Func<int, int, string> applyChanges)
        {
            apply = applyChanges;
            Text = "MultiClipboard settings";
            Font = new System.Drawing.Font("Segoe UI", 10F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new System.Drawing.Size(445, 208);

            Label capacityLabel = new Label { Text = "History size (1–200)", AutoSize = true, Left = 20, Top = 22 };
            capacity = new NumericUpDown { Left = 227, Top = 17, Width = 190, Minimum = 1, Maximum = Settings.MaxCapacity, Value = settings.Capacity };
            Label hotkeyLabel = new Label { Text = "Global shortcut", AutoSize = true, Left = 20, Top = 66 };
            hotkey = new ComboBox { Left = 227, Top = 61, Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (Hotkey choice in Hotkey.Choices) hotkey.Items.Add(choice);
            hotkey.SelectedIndex = settings.HotkeyIndex;
            error = new Label { Left = 20, Top = 108, Width = 400, Height = 44, ForeColor = System.Drawing.Color.Firebrick };
            Button save = new Button { Text = "Save", Width = 88, Height = 30, Left = 231, Top = 162 };
            Button cancel = new Button { Text = "Cancel", Width = 88, Height = 30, Left = 329, Top = 162, DialogResult = DialogResult.Cancel };
            save.Click += delegate
            {
                string message = apply((int)capacity.Value, hotkey.SelectedIndex);
                if (message != null) { error.Text = message; return; }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.AddRange(new Control[] { capacityLabel, capacity, hotkeyLabel, hotkey, error, save, cancel });
            AcceptButton = save;
            CancelButton = cancel;
        }
    }
}
