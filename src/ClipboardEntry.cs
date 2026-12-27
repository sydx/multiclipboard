using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace MultiClipboard
{
    internal sealed class ClipboardEntry : IDisposable
    {
        private readonly Dictionary<string, object> formats = new Dictionary<string, object>(StringComparer.Ordinal);
        public readonly DateTime Created = DateTime.Now;
        public string Preview { get; private set; }
        public string Kind { get; private set; }
        public string Detail { get; private set; }

        public Bitmap ThumbnailSource
        {
            get
            {
                object value;
                return formats.TryGetValue(DataFormats.Bitmap, out value) ? value as Bitmap : null;
            }
        }

        // Clone only known data types and known interoperable formats.
        // No serialized application-defined objects or delayed file contents.
        public static ClipboardEntry Capture()
        {
            IDataObject data = Clipboard.GetDataObject();
            if (data == null) return null;

            ClipboardEntry entry = new ClipboardEntry();
            try
            {
                entry.CopyText(data, DataFormats.UnicodeText);
                entry.CopyText(data, DataFormats.Text);
                entry.CopyText(data, DataFormats.OemText);
                entry.CopyText(data, DataFormats.Rtf);
                entry.CopyText(data, DataFormats.Html);
                entry.CopyText(data, DataFormats.CommaSeparatedValue);
                // Some sources supply HTML as a byte stream instead of string.
                entry.CopyStreamIfPresent(data, DataFormats.Html);
                entry.CopyStreamIfPresent(data, DataFormats.Rtf);
                entry.CopyStreamIfPresent(data, DataFormats.CommaSeparatedValue);

                if (data.GetDataPresent(DataFormats.FileDrop, false))
                {
                    string[] paths = data.GetData(DataFormats.FileDrop, false) as string[];
                    if (paths != null && paths.Length > 0)
                        entry.formats[DataFormats.FileDrop] = (string[])paths.Clone();
                }

                if (data.GetDataPresent(DataFormats.Bitmap, true))
                {
                    Image source = data.GetData(DataFormats.Bitmap, true) as Image;
                    if (source != null) entry.formats[DataFormats.Bitmap] = new Bitmap(source);
                }

                // Text synthesized from another standard representation.
                if (!entry.formats.ContainsKey(DataFormats.UnicodeText) &&
                    !entry.formats.ContainsKey(DataFormats.Text) &&
                    data.GetDataPresent(DataFormats.UnicodeText, true))
                {
                    string s = data.GetData(DataFormats.UnicodeText, true) as string;
                    if (s != null) entry.formats[DataFormats.UnicodeText] = s;
                }

                if (entry.formats.Count == 0)
                {
                    entry.Dispose();
                    return null;
                }
                entry.MakePreview();
                return entry;
            }
            catch
            {
                entry.Dispose();
                throw;
            }
        }

        private void CopyText(IDataObject data, string format)
        {
            if (!data.GetDataPresent(format, false)) return;
            object raw = data.GetData(format, false);
            string s = raw as string;
            if (s != null) formats[format] = s;
            else CopyBytes(format, raw);
        }

        private void CopyStreamIfPresent(IDataObject data, string format)
        {
            if (!formats.ContainsKey(format) && data.GetDataPresent(format, false))
                CopyBytes(format, data.GetData(format, false));
        }

        private void CopyBytes(string format, object raw)
        {
            MemoryStream stream = raw as MemoryStream;
            if (stream != null) formats[format] = stream.ToArray();
            else if (raw is byte[]) formats[format] = (byte[])((byte[])raw).Clone();
        }

        public DataObject BuildDataObject()
        {
            DataObject data = new DataObject();
            foreach (KeyValuePair<string, object> pair in formats)
            {
                object value = pair.Value;
                // WinForms transmits MemoryStream as native clipboard data.
                if (value is byte[]) value = new MemoryStream((byte[])value, false);
                // Explorer file list deliberately restored as copy, not cut.
                if (pair.Key == DataFormats.FileDrop)
                    data.SetData(pair.Key, true, value);
                else if (pair.Key == DataFormats.Bitmap)
                    data.SetData(pair.Key, true, value);
                else
                    data.SetData(pair.Key, pair.Key == DataFormats.UnicodeText || pair.Key == DataFormats.Text, value);
            }
            return data;
        }

        private string GetText(string format)
        {
            object raw;
            return formats.TryGetValue(format, out raw) ? raw as string : null;
        }

        private void MakePreview()
        {
            object value;
            if (formats.TryGetValue(DataFormats.FileDrop, out value))
            {
                string[] paths = (string[])value;
                Kind = "FILES";
                Preview = (paths.Length == 1 ? Path.GetFileName(paths[0].TrimEnd('\\', '/')) : paths.Length + " files / folders — " + Path.GetFileName(paths[0].TrimEnd('\\', '/')));
                if (String.IsNullOrEmpty(Preview)) Preview = paths[0];
                Detail = paths.Length + (paths.Length == 1 ? " path" : " paths");
                return;
            }

            string s = GetText(DataFormats.UnicodeText) ?? GetText(DataFormats.Text) ?? GetText(DataFormats.OemText);
            if (s != null)
            {
                Kind = formats.ContainsKey(DataFormats.Html) || formats.ContainsKey(DataFormats.Rtf) ? "RICH TEXT" : "TEXT";
                Preview = Compact(s, 180);
                Detail = s.Length.ToString("N0") + " characters";
                return;
            }

            Bitmap image = ThumbnailSource;
            if (image != null)
            {
                Kind = "IMAGE";
                Preview = "Image";
                Detail = image.Width + " × " + image.Height + " px";
                return;
            }

            Kind = "RICH TEXT";
            Preview = formats.ContainsKey(DataFormats.Html) ? "HTML content" : formats.ContainsKey(DataFormats.Rtf) ? "RTF content" : "Clipboard data";
            Detail = formats.Count + " format" + (formats.Count == 1 ? "" : "s");
        }

        private static string Compact(string value, int max)
        {
            StringBuilder sb = new StringBuilder();
            bool pendingSpace = false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (Char.IsWhiteSpace(c) || Char.IsControl(c))
                {
                    if (sb.Length > 0) pendingSpace = true;
                    continue;
                }
                if (pendingSpace) { sb.Append(' '); pendingSpace = false; }
                sb.Append(c);
                if (sb.Length >= max)
                {
                    if (Char.IsHighSurrogate(sb[sb.Length - 1]) && i + 1 < value.Length) sb.Append(value[++i]);
                    if (i + 1 < value.Length) sb.Append('…');
                    break;
                }
            }
            return sb.Length == 0 ? "(empty or whitespace)" : sb.ToString();
        }

        public void Dispose()
        {
            foreach (object value in formats.Values)
            {
                IDisposable disposable = value as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
            formats.Clear();
        }
    }
}
