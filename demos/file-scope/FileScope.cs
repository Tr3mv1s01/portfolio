using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FileScope
{
    internal sealed class Entry
    {
        public readonly string Name, Kind;
        public readonly long Bytes;
        public Entry(string name, string kind, long bytes) { Name = name; Kind = kind; Bytes = bytes; }
    }

    internal sealed class Inventory
    {
        public readonly List<Entry> Entries = new List<Entry>();
        public int Skipped;
        public bool LimitReached;
        public const int Limit = 50000;

        public static Inventory Scan(string folder, CancellationToken token)
        {
            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Выбранная папка является ссылкой.");
            var result = new Inventory();
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string current = pending.Pop();
                try
                {
                    foreach (string item in Directory.EnumerateFileSystemEntries(current))
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            var flags = File.GetAttributes(item);
                            if ((flags & FileAttributes.ReparsePoint) != 0) { result.Skipped++; continue; }
                            if ((flags & FileAttributes.Directory) != 0) { pending.Push(item); continue; }
                            var info = new FileInfo(item);
                            result.Entries.Add(new Entry(item.Substring(root.Length), KindFor(info.Extension), info.Length));
                            if (result.Entries.Count >= Limit) { result.LimitReached = true; return result; }
                        }
                        catch (UnauthorizedAccessException) { result.Skipped++; }
                        catch (IOException) { result.Skipped++; }
                    }
                }
                catch (UnauthorizedAccessException) { result.Skipped++; }
                catch (IOException) { result.Skipped++; }
            }
            return result;
        }

        public static string KindFor(string ext)
        {
            switch (ext.ToLowerInvariant())
            {
                case ".png": case ".jpg": case ".jpeg": case ".webp": case ".gif": return "Изображения";
                case ".wav": case ".mp3": case ".flac": case ".ogg": return "Аудио";
                case ".mp4": case ".mkv": case ".mov": case ".webm": return "Видео";
                case ".pdf": case ".txt": case ".docx": case ".csv": case ".xlsx": case ".md": return "Документы";
                case ".zip": case ".rar": case ".7z": case ".gz": return "Архивы";
                default: return "Другое";
            }
        }

        public static Inventory Demo()
        {
            var r = new Inventory();
            r.Entries.AddRange(new[] {
                new Entry(@"Биты\Ночной луп.wav", "Аудио", 955672),
                new Entry(@"Биты\Черновик.flac", "Аудио", 7300010),
                new Entry(@"Фото\снег.jpg", "Изображения", 4810293),
                new Entry(@"Фото\луна.png", "Изображения", 291340),
                new Entry(@"Проекты\отчёт.csv", "Документы", 5203),
                new Entry(@"Проекты\архив.zip", "Архивы", 52100331),
                new Entry(@"Видео\демо.mp4", "Видео", 25021200)
            });
            return r;
        }

        private static string Cell(string field)
        {
            string clean = field.TrimStart();
            if (clean.Length > 0 && "=+-@".IndexOf(clean[0]) >= 0) field = "'" + field;
            return "\"" + field.Replace("\"", "\"\"") + "\"";
        }

        public static void WriteCsv(string path, IEnumerable<Entry> rows)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var file = new StreamWriter(stream, new UTF8Encoding(true)))
            {
                file.WriteLine("Путь;Тип;Байт");
                foreach (Entry row in rows)
                    file.WriteLine(Cell(row.Name) + ";" + Cell(row.Kind) + ";" + row.Bytes.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    internal sealed class MainWindow : Form
    {
        private readonly Button choose = new Button(), demo = new Button(), export = new Button(), stop = new Button();
        private readonly TextBox filter = new TextBox();
        private readonly DataGridView table = new DataGridView();
        private readonly Label heading = new Label(), status = new Label(), filterLabel = new Label();
        private CancellationTokenSource active;
        private Inventory inventory = new Inventory();
        private Entry[] visible = new Entry[0];
        private string label = "Демо-данные";
        private static readonly Color Ink = Color.FromArgb(232, 241, 252);
        private static readonly Color Dark = Color.FromArgb(18, 27, 44);
        private static readonly Color Surface = Color.FromArgb(29, 42, 63);
        private static readonly Color Aqua = Color.FromArgb(148, 225, 209);

        public MainWindow()
        {
            Text = "Файловая опись / FileScope";
            MinimumSize = new Size(690, 440); Size = new Size(930, 600);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Dark; ForeColor = Ink; Font = new Font("Segoe UI", 10);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(18) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,50));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,51));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,37));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,37));
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            ButtonStyle(choose, "Выбрать папку", 145, true);
            ButtonStyle(demo, "Демо-данные", 137, false);
            ButtonStyle(export, "Сохранить CSV", 145, false);
            ButtonStyle(stop, "Отмена", 102, false);
            stop.Enabled = false;
            buttons.Controls.AddRange(new Control[]{choose, demo, export, stop});
            heading.Text = "Файловая опись";
            heading.Font = new Font(Font.FontFamily, 23, FontStyle.Bold);
            heading.Dock = DockStyle.Fill; heading.Margin = new Padding(0);
            var filtering = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            filterLabel.Text = "Поиск по имени или типу:"; filterLabel.AutoSize = true; filterLabel.Padding = new Padding(0,5,0,0);
            filter.Size = new Size(290,28); filter.AccessibleName = "Поиск по имени или типу";
            filter.BackColor = Surface; filter.ForeColor = Ink; filter.BorderStyle = BorderStyle.FixedSingle;
            filtering.Controls.Add(filterLabel); filtering.Controls.Add(filter);
            ConfigureTable();
            status.Dock = DockStyle.Fill; status.ForeColor = Aqua; status.TextAlign = ContentAlignment.MiddleLeft;
            status.AutoEllipsis = true;
            layout.Controls.Add(heading,0,0); layout.Controls.Add(buttons,0,1); layout.Controls.Add(filtering,0,2);
            layout.Controls.Add(table,0,3); layout.Controls.Add(status,0,4); Controls.Add(layout);
            choose.Click += async (s,e) => await PickFolder();
            demo.Click += (s,e) => ShowDemo();
            stop.Click += (s,e) => { if (active != null) active.Cancel(); };
            filter.TextChanged += (s,e) => Redraw();
            export.Click += (s,e) => Export();
            FormClosing += (s,e) => { if (active != null) active.Cancel(); };
            ShowDemo();
        }

        private static void ButtonStyle(Button b, string title, int width, bool primary)
        {
            b.Text=title; b.Size=new Size(width,36); b.Margin=new Padding(0,2,8,2);
            b.FlatStyle=FlatStyle.Flat; b.FlatAppearance.BorderColor=Color.FromArgb(67,89,116);
            b.BackColor=primary?Aqua:Surface; b.ForeColor=primary?Dark:Ink;
        }

        private void ConfigureTable()
        {
            table.Margin=new Padding(0); table.Dock=DockStyle.Fill; table.VirtualMode=true; table.ReadOnly=true;
            table.AllowUserToAddRows=false; table.AllowUserToDeleteRows=false; table.AllowUserToResizeRows=false;
            table.RowHeadersVisible=false; table.BackgroundColor=Surface; table.BorderStyle=BorderStyle.None;
            table.SelectionMode=DataGridViewSelectionMode.FullRowSelect; table.MultiSelect=false; table.AutoGenerateColumns=false;
            table.EnableHeadersVisualStyles=false;
            table.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(42,59,86);
            table.ColumnHeadersDefaultCellStyle.ForeColor=Ink; table.ColumnHeadersHeight=32;
            table.DefaultCellStyle.BackColor=Surface; table.DefaultCellStyle.ForeColor=Ink;
            table.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(33,47,70);
            table.GridColor=Color.FromArgb(48,64,92);
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText="Файл", AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill, MinimumWidth=180 });
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText="Тип", Width=145 });
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText="Размер, байт", Width=145, DefaultCellStyle=new DataGridViewCellStyle { Alignment=DataGridViewContentAlignment.MiddleRight } });
            table.CellValueNeeded += (s,e) => {
                if (e.RowIndex < 0 || e.RowIndex >= visible.Length) return;
                Entry r=visible[e.RowIndex];
                e.Value=e.ColumnIndex==0?r.Name:e.ColumnIndex==1?r.Kind:r.Bytes.ToString("N0",CultureInfo.CurrentCulture);
            };
        }

        private void ShowDemo() { inventory=Inventory.Demo(); label="Демо-данные"; filter.Clear(); Redraw(); }

        private void Redraw()
        {
            string q=filter.Text.Trim();
            visible=inventory.Entries.Where(r=>r.Name.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0 ||
                r.Kind.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).OrderBy(r=>r.Name,StringComparer.OrdinalIgnoreCase).ToArray();
            table.RowCount=visible.Length;
            table.Invalidate();
            export.Enabled=active==null && visible.Length!=0;
            status.Text=label+"   |   "+visible.Length+" из "+inventory.Entries.Count+"   |   Пропущено: "+inventory.Skipped+
                (inventory.LimitReached?"   |   Показаны первые 50 000 файлов":"");
        }

        private async Task PickFolder()
        {
            string folder;
            using (var picker=new FolderBrowserDialog { Description="Выбери папку для описи. Файлы не изменяются.", ShowNewFolderButton=false })
            {
                if (picker.ShowDialog(this)!=DialogResult.OK) return;
                folder=picker.SelectedPath;
            }
            var cancel=new CancellationTokenSource(); active=cancel;
            choose.Enabled=demo.Enabled=export.Enabled=false; stop.Enabled=true; status.Text="Читаю список файлов…";
            string notice=null;
            try { inventory=await Task.Run(()=>Inventory.Scan(folder,cancel.Token)); label="Выбранная папка"; filter.Clear(); }
            catch (OperationCanceledException) { notice="Сканирование отменено; предыдущий список сохранён."; }
            catch (IOException) { notice="Не удалось прочитать папку. Проверь доступ или выбери другую."; }
            catch (UnauthorizedAccessException) { notice="Нет доступа к папке. Выбери другую."; }
            catch (ArgumentException) { notice="Не удалось открыть выбранный путь."; }
            finally
            {
                active=null; cancel.Dispose();
                if (!IsDisposed) { choose.Enabled=demo.Enabled=true; stop.Enabled=false; Redraw(); if(notice!=null) status.Text=notice; }
            }
        }

        private void Export()
        {
            using (var picker=new SaveFileDialog { Filter="Отчёт CSV (*.csv)|*.csv", FileName="file-inventory.csv",
                AddExtension=true, DefaultExt="csv", OverwritePrompt=false })
            {
                if(picker.ShowDialog(this)!=DialogResult.OK) return;
                try { Inventory.WriteCsv(picker.FileName,visible); status.Text="Отчёт сохранён. Строк: "+visible.Length; }
                catch (IOException) { MessageBox.Show(this,"Этот файл уже существует или путь недоступен. Выбери другое имя.", "CSV не сохранён"); }
                catch (UnauthorizedAccessException) { MessageBox.Show(this,"В эту папку нет доступа на запись.", "CSV не сохранён"); }
            }
        }

        public static bool VerifyWindow()
        {
            using (var form=new MainWindow())
            {
                form.Show(); Application.DoEvents();
                bool rows=form.table.RowCount==7 && form.export.Enabled;
                form.filter.Text="аудио"; Application.DoEvents();
                return rows && form.table.RowCount==2 && form.visible.All(x=>x.Kind=="Аудио");
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if(args.Length==2 && args[0]=="--self-test") return Test(args[1]);
            Application.Run(new MainWindow()); return 0;
        }

        private static int Test(string directory)
        {
            var input=Path.Combine(directory,"input");
            Directory.CreateDirectory(Path.Combine(input,"nested"));
            File.WriteAllBytes(Path.Combine(input,"nested","A.PNG"),new byte[]{1,2,3});
            File.WriteAllBytes(Path.Combine(input,"=A.csv"),new byte[]{1});
            var rows=Inventory.Scan(input,CancellationToken.None).Entries;
            if(rows.Count!=2 || !rows.Any(x=>x.Bytes==3 && x.Kind=="Изображения" && x.Name==Path.Combine("nested","A.PNG"))) return 10;
            string csv=Path.Combine(directory,"report.csv");
            Inventory.WriteCsv(csv,rows);
            byte[] data=File.ReadAllBytes(csv);
            if(data[0]!=239 || data[1]!=187 || data[2]!=191 || !File.ReadAllText(csv).Contains("\"'=A.csv\"")) return 11;
            try { Inventory.WriteCsv(csv,rows); return 12; } catch(IOException) {}
            using(var cancel=new CancellationTokenSource())
            {
                cancel.Cancel();
                try { Inventory.Scan(input,cancel.Token); return 13; } catch(OperationCanceledException) {}
            }
            return MainWindow.VerifyWindow()?0:14;
        }
    }
}
