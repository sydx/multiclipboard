using System;
using System.Drawing;
using System.Windows.Forms;

namespace MultiClipboard
{
    internal sealed class Picker : Form
    {
        private static readonly Color Background = Color.FromArgb(24, 28, 35);
        private static readonly Color Surface = Color.FromArgb(35, 41, 50);
        private static readonly Color Selected = Color.FromArgb(43, 76, 111);
        private static readonly Color Accent = Color.FromArgb(114, 192, 255);
        private static readonly Color Muted = Color.FromArgb(172, 184, 199);
        private readonly ListBox list;
        private readonly Label status;
        private readonly Font previewFont = new Font("Segoe UI", 10.5F, FontStyle.Regular);
        private readonly Font smallFont = new Font("Segoe UI", 9F, FontStyle.Regular);
        private readonly int current;
        private bool ready;
        private bool closing;
        private bool fontsDisposed;
        private readonly Font titleFont = new Font("Segoe UI Semibold", 15F, FontStyle.Bold);
        private readonly Font formFont = new Font("Segoe UI", 10F);
        public event Action<int> Commit;
        public event Action Cancel;

        public int SelectedIndex { get { return list.SelectedIndex; } }

        public Picker(History<ClipboardEntry> history, int initial, Rectangle area, string hint)
        {
            current = history.Cursor;
            int width = Math.Min(680, Math.Max(320, area.Width - 40));
            int visibleRows = Math.Max(1, Math.Min(history.Count, Math.Min(8, (area.Height - 180) / 57)));
            int height = 113 + 57 * visibleRows;

            Text = "MultiClipboard";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Background;
            ForeColor = Color.White;
            Font = formFont;
            ClientSize = new Size(width, height);
            Location = new Point(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2);
            Padding = new Padding(14);

            Label title = new Label
            {
                Text = "Clipboard history", Font = titleFont,
                ForeColor = Color.White, Left = 17, Top = 13, Width = width - 34, Height = 31
            };
            status = new Label
            {
                ForeColor = Muted, Font = smallFont, Left = 18, Top = 43, Width = width - 36, Height = 20
            };
            list = new ListBox
            {
                Left = 14, Top = 68, Width = width - 28, Height = 57 * visibleRows,
                BackColor = Surface, ForeColor = Color.White, BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 57, IntegralHeight = false,
                HorizontalScrollbar = false
            };
            list.DrawItem += DrawEntry;
            list.SelectedIndexChanged += delegate { UpdateStatus(history.Count); };
            list.MouseDoubleClick += delegate(object sender, MouseEventArgs args)
            {
                if (list.IndexFromPoint(args.Location) >= 0) Accept();
            };
            for (int i = 0; i < history.Count; i++) list.Items.Add(history[i]);

            Label footer = new Label
            {
                Text = hint, Left = 18, Top = list.Bottom + 9, Width = width - 36, Height = 29,
                ForeColor = Muted, Font = smallFont
            };
            Controls.AddRange(new Control[] { title, status, list, footer });
            list.SelectedIndex = initial;
            UpdateStatus(history.Count);
            Shown += delegate { list.Focus(); ready = true; };
            Deactivate += delegate { if (ready && !closing) RequestCancel(); };
        }

        public void Choose(int index)
        {
            if (index >= 0 && index < list.Items.Count) list.SelectedIndex = index;
        }

        public void Dismiss()
        {
            closing = true;
            Hide();
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter) { Accept(); return true; }
            if (keyData == Keys.Escape) { RequestCancel(); return true; }
            if (keyData == Keys.Tab || keyData == (Keys.Shift | Keys.Tab))
            {
                if (list.Items.Count > 0)
                {
                    int delta = keyData == Keys.Tab ? 1 : -1;
                    list.SelectedIndex = (list.SelectedIndex + delta + list.Items.Count) % list.Items.Count;
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Accept()
        {
            Action<int> callback = Commit;
            if (!closing && list.SelectedIndex >= 0 && callback != null) callback(list.SelectedIndex);
        }

        private void RequestCancel()
        {
            Action callback = Cancel;
            if (!closing && callback != null) callback();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closing && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                BeginInvoke(new Action(RequestCancel));
                return;
            }
            base.OnFormClosing(e);
        }

        private void UpdateStatus(int count)
        {
            status.Text = String.Format("{0} of {1}  ·  {2}", list.SelectedIndex + 1, count,
                current < 0 ? "Current clipboard not in history" : "Clipboard points to entry " + (current + 1));
        }

        private void DrawEntry(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            ClipboardEntry entry = (ClipboardEntry)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Rectangle r = e.Bounds;
            using (SolidBrush bg = new SolidBrush(selected ? Selected : Surface))
                e.Graphics.FillRectangle(bg, r);
            if (selected)
            {
                using (SolidBrush accent = new SolidBrush(Accent))
                    e.Graphics.FillRectangle(accent, r.X, r.Y + 4, 3, r.Height - 8);
            }

            int x = r.X + 13;
            TextRenderer.DrawText(e.Graphics, (e.Index + 1).ToString(), smallFont,
                new Rectangle(x, r.Y + 7, 32, 24), selected ? Color.White : Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
            x += 34;
            Bitmap thumb = entry.ThumbnailSource;
            if (thumb != null)
            {
                float ratio = Math.Min(44F / thumb.Width, 44F / thumb.Height);
                int w = Math.Max(1, (int)(thumb.Width * ratio)), h = Math.Max(1, (int)(thumb.Height * ratio));
                e.Graphics.DrawImage(thumb, x + (44 - w) / 2, r.Y + (57 - h) / 2, w, h);
                x += 54;
            }

            int available = Math.Max(5, r.Right - x - 10);
            TextFormatFlags singleLine = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(e.Graphics, entry.Preview, previewFont,
                new Rectangle(x, r.Y + 4, available, 25), Color.White, singleLine);
            string subtitle = entry.Kind + "  ·  " + entry.Detail + "  ·  " + entry.Created.ToString("HH:mm:ss")
                + (e.Index == current ? "  ·  CURRENT" : "");
            TextRenderer.DrawText(e.Graphics, subtitle, smallFont,
                new Rectangle(x, r.Y + 29, available, 21), e.Index == current ? Accent : Muted, singleLine);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && !fontsDisposed)
            {
                fontsDisposed = true;
                previewFont.Dispose();
                smallFont.Dispose();
                titleFont.Dispose();
                formFont.Dispose();
            }
        }
    }
}
