using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MultiClipboard
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool created;
            using (Mutex mutex = new Mutex(true, @"Local\MultiClipboard.0.1", out created))
            {
                if (!created)
                {
                    MessageBox.Show("MultiClipboard is already running in the notification area.", "MultiClipboard", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    using (TrayApp app = new TrayApp()) Application.Run(app);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "MultiClipboard", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        private readonly Settings settings;
        private readonly History<ClipboardEntry> history;
        private readonly ListenerWindow window;
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem openItem;
        private readonly System.Windows.Forms.Timer retryTimer, releaseTimer, trayOpenTimer;
        private readonly Icon appIcon;
        private bool hotkeyRegistered, handled, writing, capturing, settingsOpen, disposed;
        private uint lastSequence;
        private int retries;
        private Picker picker;
        private IntPtr previousForeground;
        private bool commitOnRelease;

        public TrayApp()
        {
            settings = Settings.Load();
            history = new History<ClipboardEntry>(settings.Capacity);
            window = new ListenerWindow();
            window.ClipboardChanged += ClipboardChanged;
            window.HotkeyPressed += HotkeyPressed;

            retryTimer = new System.Windows.Forms.Timer { Interval = 60 };
            retryTimer.Tick += delegate { CaptureLatest(); };
            releaseTimer = new System.Windows.Forms.Timer { Interval = 25 };
            releaseTimer.Tick += delegate
            {
                if (picker != null && commitOnRelease && !Hotkey.Choices[settings.HotkeyIndex].ModifiersHeld)
                    Commit(picker.SelectedIndex);
            };

            trayOpenTimer = new System.Windows.Forms.Timer { Interval = 100 };
            trayOpenTimer.Tick += delegate { trayOpenTimer.Stop(); ShowPicker(false); };
            openItem = new ToolStripMenuItem("Open history", null, delegate { trayOpenTimer.Start(); });
            ToolStripMenuItem preferences = new ToolStripMenuItem("Settings…", null, delegate { OpenSettings(); });
            ToolStripMenuItem clear = new ToolStripMenuItem("Clear history", null, delegate { ClearHistory(); });
            ToolStripMenuItem exit = new ToolStripMenuItem("Exit", null, delegate { ExitThread(); });
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.AddRange(new ToolStripItem[] { openItem, preferences, clear, new ToolStripSeparator(), exit });

            appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray = new NotifyIcon { Icon = appIcon ?? SystemIcons.Application, ContextMenuStrip = menu, Text = "MultiClipboard", Visible = true };
            tray.DoubleClick += delegate { trayOpenTimer.Start(); };

            hotkeyRegistered = Register(settings.HotkeyIndex);
            if (!hotkeyRegistered)
            {
                int original = settings.HotkeyIndex;
                for (int i = 0; i < Hotkey.Choices.Length; i++)
                {
                    if (i == original || !Register(i)) continue;
                    settings.HotkeyIndex = i;
                    hotkeyRegistered = true;
                    break;
                }
                if (hotkeyRegistered)
                    Notify("Shortcut in use", "Using " + Hotkey.Choices[settings.HotkeyIndex].Label + " instead.");
                else
                    Notify("No global shortcut", "Open history from the tray. Choose another shortcut in Settings.");
            }
            CaptureLatest();
            UpdateTray();
        }

        private bool Register(int index)
        {
            Hotkey key = Hotkey.Choices[index];
            return Native.RegisterHotKey(window.Handle, 1, key.Modifiers | Native.MOD_NOREPEAT, (uint)key.Key);
        }

        private void ClipboardChanged()
        {
            if (disposed || writing || capturing) return;
            retries = 0;
            CaptureLatest();
        }

        private void CaptureLatest()
        {
            if (disposed || writing || capturing) return;
            uint seq = Native.GetClipboardSequenceNumber();
            if (handled && seq == lastSequence)
            {
                retryTimer.Stop();
                return;
            }

            capturing = true;
            ClipboardEntry entry = null;
            try
            {
                if (!Native.IsHistoryExcluded(window.Handle)) entry = ClipboardEntry.Capture();
                // Another application changed the clipboard while it was being read.
                if (Native.GetClipboardSequenceNumber() != seq)
                    throw new ExternalException("Clipboard changed during capture.");

                ClosePicker(false);
                if (entry == null) history.MarkUntracked();
                else
                {
                    history.Push(entry);
                    entry = null; // history now owns this snapshot
                }
                lastSequence = seq;
                handled = true;
                retries = 0;
                retryTimer.Stop();
                UpdateTray();
            }
            catch (Exception ex)
            {
                if (ex is System.Threading.ThreadAbortException || ex is AccessViolationException) throw;

                ClosePicker(false);
                history.MarkUntracked();
                if (++retries <= 20) retryTimer.Start();
                else
                {
                    retryTimer.Stop();
                    // The untracked value remains in Windows; after a stable failed
                    // read we can still let the user intentionally recall old data.
                    if (Native.GetClipboardSequenceNumber() == seq)
                    {
                        lastSequence = seq;
                        handled = true;
                    }
                    Notify("Clipboard not captured", "The clipboard was busy or contained unsupported data. Existing history is intact.");
                }
                UpdateTray();
            }
            finally
            {
                if (entry != null) entry.Dispose();
                capturing = false;
            }
        }

        private void HotkeyPressed()
        {
            if (disposed || settingsOpen) return;
            if (picker != null)
            {
                picker.Choose(history.Step(picker.SelectedIndex, 1));
                commitOnRelease = true;
                releaseTimer.Start();
                return;
            }
            ShowPicker(true);
        }

        private void ShowPicker(bool fromHotkey)
        {
            if (disposed || settingsOpen) return;
            if (picker != null) { picker.Activate(); return; }
            retries = 0;
            CaptureLatest();
            if (history.Count == 0)
            {
                Notify("Clipboard history is empty", "Copy some text, an image or files first.");
                return;
            }

            previousForeground = Native.GetForegroundWindow();
            int selected = fromHotkey ? history.Step(history.Cursor, 1) : (history.Cursor >= 0 ? history.Cursor : 0);
            Rectangle screen = previousForeground != IntPtr.Zero
                ? Screen.FromHandle(previousForeground).WorkingArea : Screen.FromPoint(Cursor.Position).WorkingArea;
            string hint = fromHotkey
                ? "Repeat shortcut to cycle  ·  Release modifiers to select  ·  Esc cancel"
                : "↑ ↓ or Tab to cycle  ·  Enter or double-click to select  ·  Esc cancel";
            Picker newPicker = new Picker(history, selected, screen, hint);
            newPicker.Commit += Commit;
            newPicker.Cancel += delegate { ClosePicker(true); };
            picker = newPicker;
            commitOnRelease = fromHotkey;
            picker.Show();
            if (picker == newPicker)
            {
                picker.Activate();
                if (commitOnRelease) releaseTimer.Start();
            }
        }

        private void Commit(int index)
        {
            if (picker == null || index < 0 || index >= history.Count) return;
            // Don't overwrite newly copied content that arrived before the
            // listener had time to process it.
            if (!handled || Native.GetClipboardSequenceNumber() != lastSequence)
            {
                ClosePicker(false);
                retries = 0;
                CaptureLatest();
                return;
            }

            if (index != history.Cursor)
            {
                writing = true;
                try
                {
                    Clipboard.SetDataObject(history[index].BuildDataObject(), true, 8, 35);
                    // Our own clipboard update is a pointer move, not a new item.
                    lastSequence = Native.GetClipboardSequenceNumber();
                    handled = true;
                    history.Select(index);
                }
                catch (Exception ex)
                {
                    if (ex is System.Threading.ThreadAbortException || ex is AccessViolationException) throw;
                    Notify("Could not restore clipboard", "Another application may be using the clipboard. Try again.");
                }
                finally { writing = false; }
            }
            ClosePicker(true);
            UpdateTray();
        }

        private void ClosePicker(bool restoreFocus)
        {
            if (picker == null) return;
            releaseTimer.Stop();
            Picker old = picker;
            picker = null;
            commitOnRelease = false;
            IntPtr previous = previousForeground;
            previousForeground = IntPtr.Zero;
            old.Dismiss();
            old.Dispose();
            if (restoreFocus && previous != IntPtr.Zero && Native.IsWindow(previous))
                Native.SetForegroundWindow(previous);
        }

        private void OpenSettings()
        {
            if (disposed || settingsOpen) return;
            ClosePicker(false);
            settingsOpen = true;
            try
            {
                using (SettingsForm form = new SettingsForm(settings, ApplySettings)) form.ShowDialog();
            }
            finally { settingsOpen = false; }
        }

        private string ApplySettings(int capacity, int hotkeyIndex)
        {
            int oldIndex = settings.HotkeyIndex;
            bool oldRegistered = hotkeyRegistered;
            if (hotkeyIndex != oldIndex || !hotkeyRegistered)
            {
                if (hotkeyRegistered) Native.UnregisterHotKey(window.Handle, 1);
                hotkeyRegistered = Register(hotkeyIndex);
                if (!hotkeyRegistered)
                {
                    if (oldRegistered) hotkeyRegistered = Register(oldIndex);
                    UpdateTray();
                    return "That shortcut is already in use. Choose another.";
                }
            }

            Settings proposed = new Settings { Capacity = capacity, HotkeyIndex = hotkeyIndex };
            try { proposed.Save(); }
            catch (Exception ex)
            {
                if (!(ex is System.IO.IOException) && !(ex is UnauthorizedAccessException) && !(ex is System.Security.SecurityException)) throw;
                if (hotkeyIndex != oldIndex || !oldRegistered)
                {
                    Native.UnregisterHotKey(window.Handle, 1);
                    hotkeyRegistered = oldRegistered && Register(oldIndex);
                }
                UpdateTray();
                return "Settings could not be saved. Check folder permissions.";
            }
            settings.Capacity = capacity;
            settings.HotkeyIndex = hotkeyIndex;
            history.Resize(capacity);
            UpdateTray();
            return null;
        }

        private void ClearHistory()
        {
            ClosePicker(false);
            history.Clear();
            // Leave the actual clipboard untouched and mark its present value
            // as deliberately cleared from our history.
            handled = true;
            lastSequence = Native.GetClipboardSequenceNumber();
            retryTimer.Stop();
            retries = 0;
            UpdateTray();
        }

        private void UpdateTray()
        {
            if (tray == null) return;
            string shortcut = hotkeyRegistered ? Hotkey.Choices[settings.HotkeyIndex].Label : "no hotkey";
            tray.Text = "MultiClipboard (" + history.Count + "/" + history.Capacity + ") · " + shortcut;
            openItem.Text = "Open history (" + history.Count + ") — " + shortcut;
        }

        private void Notify(string title, string message)
        {
            if (tray != null && !disposed) tray.ShowBalloonTip(3500, title, message, ToolTipIcon.Info);
        }

        protected override void ExitThreadCore()
        {
            Dispose();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                ClosePicker(false);
                disposed = true;
                retryTimer.Stop();
                releaseTimer.Stop();
                retryTimer.Dispose();
                releaseTimer.Dispose();
                trayOpenTimer.Stop();
                trayOpenTimer.Dispose();
                window.Dispose();
                tray.Visible = false;
                ContextMenuStrip menu = tray.ContextMenuStrip;
                tray.Dispose();
                if (appIcon != null) appIcon.Dispose();
                if (menu != null) menu.Dispose();
                history.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
