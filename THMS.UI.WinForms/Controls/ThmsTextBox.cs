namespace THMS.UI.WinForms.Controls
{
    public class ThmsTextBox : TextBox
    {
        public ThmsTextBox()
        {
            AllowDrop = true;
        }

        internal void InsertText(string text) => Insert(text);

        protected override void OnDragEnter(DragEventArgs e)
        {
            e.Effect = EffectFor(e);
            base.OnDragEnter(e);
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            e.Effect = EffectFor(e);
            base.OnDragOver(e);
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            if (!ReadOnly && Read(e.Data) is string text)
            {
                var index = GetCharIndexFromPosition(PointToClient(new Point(e.X, e.Y)));
                Focus();
                SelectionStart = Math.Min(index, Text.Length);
                SelectionLength = 0;
                Insert(text);
            }

            base.OnDragDrop(e);
        }

        private DragDropEffects EffectFor(DragEventArgs e)
        {
            var allowed = !ReadOnly && HasText(e.Data) && (e.AllowedEffect & DragDropEffects.Copy) != 0;
            return allowed ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void Insert(string text)
        {
            if (ReadOnly)
                return;
            text = Normalize(text);
            if (text.Length == 0)
                return;
            Paste(text);
        }

        private string Normalize(string text)
        {
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            if (!Multiline)
                return text.Replace('\n', ' ');
            return text.TrimEnd('\n');
        }

        private static bool HasText(IDataObject? data) =>
            data is not null && (
                data.GetDataPresent(DataFormats.UnicodeText, autoConvert: true)
                || data.GetDataPresent(DataFormats.Text, autoConvert: true));

        private static string? Read(IDataObject? data)
        {
            if (data is null)
                return null;
            foreach (var format in new[] { DataFormats.UnicodeText, DataFormats.Text })
            {
                if (!data.GetDataPresent(format, autoConvert: true))
                    continue;
                try
                {
                    if (data.GetData(format, autoConvert: true) is string text)
                        return text;
                }
                catch (Exception)
                {
                    // The source can refuse a format. Try the next one.
                }
            }

            return null;
        }
    }
}
