using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ICPlate2XTQC
{
    public class AppSettings
    {
        public string lang { get; set; }   // "id" or "en"
        public string theme { get; set; }  // "light" or "dark"
        public bool hqInvert { get; set; } // true: Actual < Target -> HQ - (inverted)
        public double hqGain { get; set; } // |dActual / dHQ|, e.g. 1.0 for 1:1 response (verified ~0.97)
        public bool soundEnabled { get; set; } // PASS/WARN/FAIL/22-complete beep

        public AppSettings()
        {
            lang = "id";
            theme = "light";
            hqInvert = true;
            hqGain = 1.0;
            soundEnabled = true;
        }

        private static string SettingsPath()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "iCPlate2XTQC");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.json");
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "icplate2xtqc_settings.json");
            }
        }

        public static AppSettings Load()
        {
            try
            {
                string p = SettingsPath();
                if (File.Exists(p))
                {
                    var ser = new JavaScriptSerializer();
                    var s = ser.Deserialize<AppSettings>(File.ReadAllText(p));
                    if (s != null)
                    {
                        if (s.lang != "en") s.lang = "id";
                        if (s.theme != "dark") s.theme = "light";
                        if (s.hqGain < 0.1 || s.hqGain > 10.0) s.hqGain = 1.0;
                        return s;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                var ser = new JavaScriptSerializer();
                File.WriteAllText(SettingsPath(), ser.Serialize(this));
            }
            catch { }
        }
    }

    static class Consts
    {
        public static readonly int[] PATCHES = { 2, 4, 6, 8, 10, 15, 20, 30, 40, 45, 50, 55, 60, 70, 80, 85, 90, 92, 94, 96, 98, 100 };
        public static readonly int[] PROFILE_STEPS = { 2, 4, 6, 8, 10, 15, 20, 30, 40, 50, 60, 70, 80, 85, 90, 95, 100 };
        public static readonly string[] CHANNELS = { "C", "M", "Y", "K" };
        public static readonly string[] MONTHS_SHORT_ID = { "Jan", "Feb", "Mar", "Apr", "Mei", "Jun", "Jul", "Agu", "Sep", "Okt", "Nov", "Des" };
        public static readonly string[] MONTHS_SHORT_EN = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };
        public static readonly string[] MONTHS_FOLDER = {
            "01-Januari", "02-Februari", "03-Maret", "04-April",
            "05-Mei", "06-Juni", "07-Juli", "08-Agustus",
            "09-September", "10-Oktober", "11-November", "12-Desember"
        };
        public static readonly Color[] PALETTE_LIGHT = {
            Color.FromArgb(6, 182, 212),
            Color.FromArgb(236, 72, 153),
            Color.FromArgb(217, 158, 0),
            Color.FromArgb(15, 23, 42),
            Color.FromArgb(99, 102, 241),
            Color.FromArgb(16, 185, 129),
            Color.FromArgb(239, 68, 68),
            Color.FromArgb(139, 92, 246)
        };
        public static readonly Color[] PALETTE_DARK = {
            Color.FromArgb(34, 211, 238),
            Color.FromArgb(244, 114, 182),
            Color.FromArgb(251, 191, 36),
            Color.FromArgb(226, 232, 240),
            Color.FromArgb(129, 140, 248),
            Color.FromArgb(52, 211, 153),
            Color.FromArgb(248, 113, 113),
            Color.FromArgb(167, 139, 250)
        };

        public static Color ChannelColor(string ch, bool dark)
        {
            if (ch == "C") return dark ? Color.FromArgb(34, 211, 238) : Color.FromArgb(6, 182, 212);
            if (ch == "M") return dark ? Color.FromArgb(244, 114, 182) : Color.FromArgb(236, 72, 153);
            if (ch == "Y") return dark ? Color.FromArgb(250, 204, 21) : Color.FromArgb(217, 160, 0);
            return dark ? Color.FromArgb(226, 232, 240) : Color.FromArgb(15, 23, 42);
        }

        public static Dictionary<string, double> LinearMap()
        {
            var d = new Dictionary<string, double>();
            foreach (int p in PROFILE_STEPS) d[p.ToString()] = (double)p;
            return d;
        }

        public static Dictionary<string, Dictionary<string, double>> DefaultTargets()
        {
            var d = new Dictionary<string, Dictionary<string, double>>();
            foreach (string ch in CHANNELS) d[ch] = LinearMap();
            return d;
        }

        public static Dictionary<string, Dictionary<string, double>> EmptyValues()
        {
            var d = new Dictionary<string, Dictionary<string, double>>();
            foreach (string ch in CHANNELS) d[ch] = new Dictionary<string, double>();
            return d;
        }

        public static string CleanPart(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string cleaned = Regex.Replace(s.Trim(), @"[\\/:*?""<>|]+", "");
            return Regex.Replace(cleaned, @"\s+", " ").Trim();
        }

        public static string SuggestFileName(string jobName, string designCode, string ext)
        {
            string a = CleanPart(jobName);
            string b = CleanPart(designCode);
            string name;
            if (a.Length > 0 && b.Length > 0) name = a + "_" + b;
            else if (a.Length > 0) name = a;
            else if (b.Length > 0) name = b;
            else name = "QC iCPlate2XT";
            return name + "." + ext;
        }

        public static string DefaultExportDir(string dateStr)
        {
            DateTime dt;
            if (!DateTime.TryParseExact(dateStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                dt = DateTime.Today;
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string dir = Path.Combine(docs, "iCPlate2 XT QC", dt.Year.ToString(), MONTHS_FOLDER[dt.Month - 1]);
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        public static double? ParseDot(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string norm = raw.Replace("%", " ").Replace(",", ".");
            MatchCollection ms = Regex.Matches(norm, @"-?\d+(?:\.\d+)?");
            foreach (Match m in ms)
            {
                double v;
                if (double.TryParse(m.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out v))
                {
                    if (v >= 0.0 && v <= 100.0) return Math.Round(v, 2);
                }
            }
            return null;
        }
    }

    public class ProfileData
    {
        public string id { get; set; }
        public string name { get; set; }
        public double passTol { get; set; }
        public double warnTol { get; set; }
        public Dictionary<string, Dictionary<string, double>> targets { get; set; }

        public ProfileData()
        {
            id = "p_std";
            name = "Standar Linear (Default)";
            passTol = 1.0;
            warnTol = 2.0;
            targets = Consts.DefaultTargets();
        }

        public double GetTarget(string ch, int patch)
        {
            Dictionary<string, double> map = null;
            if (targets != null && targets.ContainsKey(ch)) map = targets[ch];
            if (Array.IndexOf(Consts.PROFILE_STEPS, patch) >= 0)
            {
                double exact;
                if (map != null && map.TryGetValue(patch.ToString(), out exact)) return exact;
                return (double)patch;
            }
            int lo = Consts.PROFILE_STEPS[0];
            int hi = Consts.PROFILE_STEPS[Consts.PROFILE_STEPS.Length - 1];
            for (int i = 0; i < Consts.PROFILE_STEPS.Length - 1; i++)
            {
                if (patch >= Consts.PROFILE_STEPS[i] && patch <= Consts.PROFILE_STEPS[i + 1])
                {
                    lo = Consts.PROFILE_STEPS[i];
                    hi = Consts.PROFILE_STEPS[i + 1];
                    break;
                }
            }
            double y0 = lo;
            double y1 = hi;
            if (map != null)
            {
                double tmp;
                if (map.TryGetValue(lo.ToString(), out tmp)) y0 = tmp;
                if (map.TryGetValue(hi.ToString(), out tmp)) y1 = tmp;
            }
            if (hi == lo) return y0;
            return Math.Round(y0 + ((double)(patch - lo) / (double)(hi - lo)) * (y1 - y0), 2);
        }
    }

    public class VariantData
    {
        public string id { get; set; }
        public string name { get; set; }
        public bool visible { get; set; }
        public Dictionary<string, Dictionary<string, double>> values { get; set; }

        public VariantData()
        {
            id = "v_1";
            name = "Tembakan 1";
            visible = true;
            values = Consts.EmptyValues();
        }
    }

    public class JobData
    {
        public string jobName { get; set; }
        public string designCode { get; set; }
        public string jobDate { get; set; }
        public string machineSpeed { get; set; }
        public string machineCounter { get; set; }
        public string operatorName { get; set; }
        public string activeProfileId { get; set; }
        public List<ProfileData> profiles { get; set; }
        public List<VariantData> variants { get; set; }

        public JobData()
        {
            jobName = "";
            designCode = "";
            jobDate = DateTime.Today.ToString("yyyy-MM-dd");
            machineSpeed = "";
            machineCounter = "";
            operatorName = "";
            activeProfileId = "p_std";
            profiles = new List<ProfileData>();
            profiles.Add(new ProfileData());
            variants = new List<VariantData>();
            variants.Add(new VariantData());
        }

        public void EnsureValid()
        {
            if (profiles == null || profiles.Count == 0)
            {
                profiles = new List<ProfileData>();
                profiles.Add(new ProfileData());
            }
            foreach (ProfileData p in profiles)
            {
                if (p.passTol <= 0) p.passTol = 1.0;
                if (p.warnTol < p.passTol) p.warnTol = Math.Max(2.0, p.passTol * 2.0);
                if (p.targets == null) p.targets = Consts.DefaultTargets();
                foreach (string ch in Consts.CHANNELS)
                {
                    if (!p.targets.ContainsKey(ch) || p.targets[ch] == null) p.targets[ch] = Consts.LinearMap();
                }
            }
            if (variants == null || variants.Count == 0)
            {
                variants = new List<VariantData>();
                variants.Add(new VariantData());
            }
            foreach (VariantData v in variants)
            {
                if (v.values == null) v.values = Consts.EmptyValues();
                foreach (string ch in Consts.CHANNELS)
                {
                    if (!v.values.ContainsKey(ch) || v.values[ch] == null) v.values[ch] = new Dictionary<string, double>();
                }
            }
            if (!profiles.Any(x => x.id == activeProfileId)) activeProfileId = profiles[0].id;
            if (string.IsNullOrEmpty(jobDate)) jobDate = DateTime.Today.ToString("yyyy-MM-dd");
        }

        public ProfileData GetActiveProfile()
        {
            EnsureValid();
            foreach (ProfileData p in profiles)
            {
                if (p.id == activeProfileId) return p;
            }
            return profiles[0];
        }

        public void ComputeStats(string chFilter, out int total, out int pass, out int warn, out int fail, out double avgAbs, out double maxAbs)
        {
            total = 0; pass = 0; warn = 0; fail = 0;
            double sumAbs = 0; maxAbs = 0;
            ProfileData prof = GetActiveProfile();
            string[] chs = (chFilter == "ALL") ? Consts.CHANNELS : new string[] { chFilter };
            foreach (VariantData v in variants)
            {
                foreach (string ch in chs)
                {
                    if (!v.values.ContainsKey(ch)) continue;
                    Dictionary<string, double> map = v.values[ch];
                    foreach (int p in Consts.PATCHES)
                    {
                        double val;
                        if (!map.TryGetValue(p.ToString(), out val)) continue;
                        double d = Math.Abs(val - prof.GetTarget(ch, p));
                        total++;
                        sumAbs += d;
                        if (d > maxAbs) maxAbs = d;
                        if (d <= prof.passTol) pass++;
                        else if (d <= prof.warnTol) warn++;
                        else fail++;
                    }
                }
            }
            avgAbs = total > 0 ? sumAbs / total : 0.0;
        }
    }

    public class SummaryItem
    {
        public string FileName;
        public JobData Job;
    }

    public class ChartSeries
    {
        public string Label;
        public Color Color;
        public bool Dashed;
        public double?[] Values;
    }

    public class LineChartPanel : Panel
    {
        public string Title = "";
        public bool DevMode = false;
        public bool DarkMode = false;
        public List<ChartSeries> Series = new List<ChartSeries>();

        public LineChartPanel()
        {
            this.DoubleBuffered = true;
            this.BackColor = Color.White;
            this.BorderStyle = BorderStyle.FixedSingle;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = this.ClientSize.Width;
            int h = this.ClientSize.Height;
            if (w < 120 || h < 100) return;

            int ml = 46, mr = 16, mt = 32, mb = 48;
            int pw = w - ml - mr;
            int ph = h - mt - mb;

            Color titleColor = DarkMode ? Color.FromArgb(241, 245, 249) : Color.Black;
            Color labelColor = DarkMode ? Color.FromArgb(148, 163, 184) : Color.DimGray;
            Color gridColor = DarkMode ? Color.FromArgb(51, 65, 85) : Color.FromArgb(230, 235, 240);
            Color axisColor = DarkMode ? Color.FromArgb(100, 116, 139) : Color.FromArgb(148, 163, 184);

            using (var tf = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            using (var tbr = new SolidBrush(titleColor))
                g.DrawString(Title, tf, tbr, 10, 8);

            double yMin = 0, yMax = 100;
            if (DevMode) { yMin = -6; yMax = 6; }

            using (var gridPen = new Pen(gridColor))
            using (var axisPen = new Pen(axisColor))
            using (var lbr = new SolidBrush(labelColor))
            using (var lf = new Font("Segoe UI", 7.5f))
            {
                int steps = DevMode ? 6 : 5;
                for (int i = 0; i <= steps; i++)
                {
                    double yv = yMin + (yMax - yMin) * i / steps;
                    float py = mt + ph - (float)((yv - yMin) / (yMax - yMin) * ph);
                    g.DrawLine(gridPen, ml, py, ml + pw, py);
                    string lbl = DevMode ? yv.ToString("0") + "%" : yv.ToString("0");
                    SizeF sz = g.MeasureString(lbl, lf);
                    g.DrawString(lbl, lf, lbr, ml - sz.Width - 4, py - sz.Height / 2);
                }
                g.DrawRectangle(axisPen, ml, mt, pw, ph);

                for (int xv = 0; xv <= 100; xv += 10)
                {
                    float px = ml + (float)xv / 100f * pw;
                    if (xv > 0 && xv < 100) g.DrawLine(gridPen, px, mt, px, mt + ph);
                    string xl = xv.ToString() + "%";
                    SizeF sz = g.MeasureString(xl, lf);
                    g.DrawString(xl, lf, lbr, px - sz.Width / 2, mt + ph + 4);
                }
            }

            foreach (ChartSeries s in Series)
            {
                if (s.Values == null) continue;
                using (var pen = new Pen(s.Color, s.Dashed ? 1.6f : 2.2f))
                {
                    if (s.Dashed) pen.DashStyle = DashStyle.Dash;
                    PointF? prev = null;
                    for (int i = 0; i < Math.Min(Consts.PATCHES.Length, s.Values.Length); i++)
                    {
                        double? vv = s.Values[i];
                        if (!vv.HasValue) { prev = null; continue; }
                        double clamped = Math.Max(yMin, Math.Min(yMax, vv.Value));
                        float px = ml + (float)Consts.PATCHES[i] / 100f * pw;
                        float py = mt + ph - (float)((clamped - yMin) / (yMax - yMin) * ph);
                        PointF cur = new PointF(px, py);
                        if (prev.HasValue) g.DrawLine(pen, prev.Value, cur);
                        if (!s.Dashed)
                        {
                            using (var br = new SolidBrush(s.Color))
                                g.FillEllipse(br, px - 2.8f, py - 2.8f, 5.6f, 5.6f);
                        }
                        prev = cur;
                    }
                }
            }

            using (var lf = new Font("Segoe UI", 8f))
            using (var tbr = new SolidBrush(titleColor))
            {
                float lx = ml;
                float ly = h - 22;
                foreach (ChartSeries s in Series)
                {
                    using (var br = new SolidBrush(s.Color))
                        g.FillRectangle(br, lx, ly + 3, 12, 8);
                    g.DrawString(s.Label, lf, tbr, lx + 16, ly);
                    lx += g.MeasureString(s.Label, lf).Width + 28;
                    if (lx > w - 80) break;
                }
            }
        }
    }

    public class BarChartPanel : Panel
    {
        public string Title = "";
        public bool DarkMode = false;
        public string[] Labels = new string[0];
        public double?[] Values = new double?[0];

        public BarChartPanel()
        {
            this.DoubleBuffered = true;
            this.BackColor = Color.White;
            this.BorderStyle = BorderStyle.FixedSingle;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = this.ClientSize.Width;
            int h = this.ClientSize.Height;
            if (w < 120 || h < 100) return;

            int ml = 46, mr = 16, mt = 32, mb = 32;
            int pw = w - ml - mr;
            int ph = h - mt - mb;

            Color titleColor = DarkMode ? Color.FromArgb(241, 245, 249) : Color.Black;
            Color labelColor = DarkMode ? Color.FromArgb(148, 163, 184) : Color.DimGray;
            Color gridColor = DarkMode ? Color.FromArgb(51, 65, 85) : Color.FromArgb(230, 235, 240);
            Color axisColor = DarkMode ? Color.FromArgb(100, 116, 139) : Color.FromArgb(148, 163, 184);
            Color valColor = DarkMode ? Color.FromArgb(110, 231, 183) : Color.DarkGreen;

            using (var tf = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            using (var tbr = new SolidBrush(titleColor))
                g.DrawString(Title, tf, tbr, 10, 8);

            using (var gridPen = new Pen(gridColor))
            using (var axisPen = new Pen(axisColor))
            using (var lbr = new SolidBrush(labelColor))
            using (var vbr = new SolidBrush(valColor))
            using (var lf = new Font("Segoe UI", 7.5f))
            {
                for (int i = 0; i <= 5; i++)
                {
                    double yv = i * 20;
                    float py = mt + ph - (float)(yv / 100.0 * ph);
                    g.DrawLine(gridPen, ml, py, ml + pw, py);
                    string lbl = yv.ToString("0") + "%";
                    SizeF sz = g.MeasureString(lbl, lf);
                    g.DrawString(lbl, lf, lbr, ml - sz.Width - 4, py - sz.Height / 2);
                }
                g.DrawRectangle(axisPen, ml, mt, pw, ph);

                if (Labels == null || Labels.Length == 0) return;
                float slot = (float)pw / Labels.Length;
                float bw = Math.Max(4f, slot * 0.62f);
                using (var br = new SolidBrush(Color.FromArgb(16, 185, 129)))
                {
                    for (int i = 0; i < Labels.Length; i++)
                    {
                        float cx = ml + slot * i + slot / 2f;
                        if (i < Values.Length && Values[i].HasValue)
                        {
                            double val = Math.Max(0, Math.Min(100, Values[i].Value));
                            float bh = (float)(val / 100.0 * ph);
                            g.FillRectangle(br, cx - bw / 2f, mt + ph - bh, bw, bh);
                            string vt = val.ToString("0") + "%";
                            SizeF vs = g.MeasureString(vt, lf);
                            if (slot >= 28)
                                g.DrawString(vt, lf, vbr, cx - vs.Width / 2f, mt + ph - bh - vs.Height - 1);
                        }
                        SizeF ls = g.MeasureString(Labels[i], lf);
                        g.DrawString(Labels[i], lf, lbr, cx - ls.Width / 2f, mt + ph + 4);
                    }
                }
            }
        }
    }

    public class MainForm : Form
    {
        private AppSettings settings = AppSettings.Load();
        private JobData job = new JobData();
        private int activeVar = 0;
        private string activeCh = "C";
        private int activePatchIdx = 0;
        private int editProfIdx = 0;
        private string profCh = "C";
        private string cmpCh = "C";
        private string sumCh = "ALL";
        private List<SummaryItem> summaryJobs = new List<SummaryItem>();
        private SerialPort serialPort;
        private string serialBuffer = "";
        private JavaScriptSerializer serializer = new JavaScriptSerializer();
        private bool suppressGridEvents = false;
        private bool suppressSettingEvents = false;
        private bool isDirty = false;
        private CheckBox chkSoundEnabled;

        private bool IsEn { get { return settings.lang == "en"; } }
        private bool IsDark { get { return settings.theme == "dark"; } }
        private string T(string id, string en) { return IsEn ? en : id; }

        // Layout
        private TabControl tabs;
        private TabPage tabMeasure, tabCompare, tabProfiles, tabSummary, tabSerial, tabSettings;
        private Panel topPanel, statusPanel;

        // Header
        private Button btnSave, btnOpen, btnOpenSettings;
        private Label lblConnStatus, lblStatusBar;

        // Measure controls
        private GroupBox grpMeta;
        private Label lblMetaJob, lblMetaCode, lblMetaDate, lblMetaSpeed, lblMetaCounter, lblMetaOp, lblMetaProf, lblPasteTitle, lblKpiMeasure;
        private Button btnSecond, btnRename, btnSim, btnClrCh, btnParse;
        private TextBox txtJobName, txtDesignCode, txtSpeed, txtCounter, txtOperator, txtPaste;
        private DateTimePicker dtpJobDate;
        private ComboBox cmbMainProfile;
        private FlowLayoutPanel flpVariants;
        private Button[] chButtons = new Button[4];
        private DataGridView dgvMeasure;
        private LineChartPanel chartMeasure;
        private CheckBox chkSingleTarget, chkSingleAllCmyk, chkSingleDev;

        // Compare controls
        private Label lblCmpCh;
        private ComboBox cmbCmpCh;
        private CheckBox chkCmpTarget, chkCmpDev;
        private FlowLayoutPanel flpCmpToggles;
        private DataGridView dgvCompare;
        private LineChartPanel chartCompare;

        // Profile controls
        private ListBox lstProfiles;
        private TextBox txtProfName, txtNewProfName;
        private NumericUpDown numPassTol, numWarnTol;
        private ComboBox cmbProfCh;
        private DataGridView dgvProfTargets;
        private Label lblProfName, lblProfCh;
        private Button btnAddP, btnUseP, btnDelP, btnCopyAll, btnResetLin;

        // Summary controls
        private Button btnImp, btnAddCur, btnClrSum;
        private RadioButton rbYear, rbMonth, rbRange;
        private NumericUpDown numSumYear;
        private ComboBox cmbSumMonth, cmbSumCh;
        private DateTimePicker dtpSumStart, dtpSumEnd;
        private Label lblSumKpi;
        private BarChartPanel chartSummary;
        private DataGridView dgvSummary;

        // Serial controls
        private Button btnRefPorts, btnConnect, btnDisconnect;
        private ComboBox cmbPorts, cmbBaud;
        private Label lblBaud, lblExportDir;
        private TextBox txtSerialLog;

        // Settings controls
        private GroupBox grpLang, grpTheme, grpHqRip;
        private RadioButton rbLangId, rbLangEn, rbThemeLight, rbThemeDark, rbHqInvert, rbHqNormal;
        private NumericUpDown numHqGain;
        private Label lblHqGain, lblHqFormula, lblSettingsNote;

        public MainForm()
        {
            this.Text = "iCPlate2 XT QC Logger";
            this.Size = new Size(1280, 780);
            this.MinimumSize = new Size(820, 560);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Segoe UI", 9f);
            this.FormClosing += MainForm_FormClosing;

            LoadGlobalProfiles();
            BuildUI();
            ApplyTheme();
            ApplyLanguage();
            RefreshAll();
            RefreshPorts();
            TryRestoreAutosave();
        }

        private void BuildUI()
        {
            topPanel = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Color.FromArgb(15, 23, 42) };
            var lblTitle = new Label { Text = "iCPlate2 XT QC Logger", ForeColor = Color.White, Font = new Font("Segoe UI", 12f, FontStyle.Bold), Location = new Point(14, 11), AutoSize = true };
            btnSave = new Button { Text = "Save As Job", Location = new Point(260, 9), Size = new Size(110, 28), BackColor = Color.FromArgb(5, 150, 105), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Tag = "accent" };
            btnOpen = new Button { Text = "Buka File Job", Location = new Point(378, 9), Size = new Size(110, 28), BackColor = Color.FromArgb(51, 65, 85), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Tag = "accent" };
            btnOpenSettings = new Button { Text = "Pengaturan", Location = new Point(496, 9), Size = new Size(96, 28), BackColor = Color.FromArgb(30, 41, 59), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Tag = "accent" };
            lblConnStatus = new Label { Text = "● Serial Belum Terhubung", ForeColor = Color.LightGray, Location = new Point(608, 15), AutoSize = true };
            btnSave.Click += delegate { SaveJobFile(); };
            btnOpen.Click += delegate { OpenJobFile(); };
            btnOpenSettings.Click += delegate { tabs.SelectedTab = tabSettings; };
            topPanel.Controls.AddRange(new Control[] { lblTitle, btnSave, btnOpen, btnOpenSettings, lblConnStatus });

            statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 24, BackColor = Color.FromArgb(241, 245, 249) };
            lblStatusBar = new Label { Text = "", Location = new Point(10, 4), AutoSize = true, ForeColor = Color.FromArgb(51, 65, 85) };
            statusPanel.Controls.Add(lblStatusBar);

            tabs = new TabControl { Dock = DockStyle.Fill };
            tabMeasure = BuildMeasureTab();
            tabCompare = BuildCompareTab();
            tabProfiles = BuildProfilesTab();
            tabSummary = BuildSummaryTab();
            tabSerial = BuildSerialTab();
            tabSettings = BuildSettingsTab();
            tabs.TabPages.Add(tabMeasure);
            tabs.TabPages.Add(tabCompare);
            tabs.TabPages.Add(tabProfiles);
            tabs.TabPages.Add(tabSummary);
            tabs.TabPages.Add(tabSerial);
            tabs.TabPages.Add(tabSettings);
            tabs.SelectedIndexChanged += delegate { RefreshAll(); };

            this.Controls.Add(tabs);
            this.Controls.Add(topPanel);
            this.Controls.Add(statusPanel);
        }

        private TabPage BuildMeasureTab()
        {
            var page = new TabPage("Pengukuran");
            var top = new Panel { Dock = DockStyle.Top, Height = 158, Padding = new Padding(8) };

            grpMeta = new GroupBox { Text = "Data Job & Mesin", Location = new Point(8, 4), Size = new Size(1220, 84), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            // Row 1 (fits cleanly even on 1024x768)
            lblMetaJob = new Label { Text = "Nama Job:", Location = new Point(10, 22), AutoSize = true };
            txtJobName = new TextBox { Location = new Point(84, 19), Width = 176 };
            lblMetaCode = new Label { Text = "Kode Design:", Location = new Point(272, 22), AutoSize = true };
            txtDesignCode = new TextBox { Location = new Point(362, 19), Width = 128 };
            lblMetaDate = new Label { Text = "Tanggal:", Location = new Point(504, 22), AutoSize = true };
            dtpJobDate = new DateTimePicker { Location = new Point(564, 19), Width = 108, Format = DateTimePickerFormat.Short };
            lblMetaSpeed = new Label { Text = "Speed:", Location = new Point(686, 22), AutoSize = true };
            txtSpeed = new TextBox { Location = new Point(738, 19), Width = 84 };
            // Row 2
            lblMetaCounter = new Label { Text = "Counter:", Location = new Point(10, 52), AutoSize = true };
            txtCounter = new TextBox { Location = new Point(84, 49), Width = 120 };
            lblMetaOp = new Label { Text = "Operator:", Location = new Point(218, 52), AutoSize = true };
            txtOperator = new TextBox { Location = new Point(286, 49), Width = 158 };
            lblMetaProf = new Label { Text = "Profil:", Location = new Point(460, 52), AutoSize = true };
            cmbMainProfile = new ComboBox { Location = new Point(512, 49), Width = 230, DropDownStyle = ComboBoxStyle.DropDownList };
            grpMeta.Controls.AddRange(new Control[] { lblMetaJob, txtJobName, lblMetaCode, txtDesignCode, lblMetaDate, dtpJobDate, lblMetaSpeed, txtSpeed, lblMetaCounter, txtCounter, lblMetaOp, txtOperator, lblMetaProf, cmbMainProfile });

            txtJobName.TextChanged += delegate { job.jobName = txtJobName.Text; if (!suppressGridEvents) MarkDirty(); };
            txtDesignCode.TextChanged += delegate { job.designCode = txtDesignCode.Text; if (!suppressGridEvents) MarkDirty(); };
            dtpJobDate.ValueChanged += delegate { job.jobDate = dtpJobDate.Value.ToString("yyyy-MM-dd"); UpdateExportDirLabel(); if (!suppressGridEvents) MarkDirty(); };
            txtSpeed.TextChanged += delegate { job.machineSpeed = txtSpeed.Text; if (!suppressGridEvents) MarkDirty(); };
            txtCounter.TextChanged += delegate { job.machineCounter = txtCounter.Text; if (!suppressGridEvents) MarkDirty(); };
            txtOperator.TextChanged += delegate { job.operatorName = txtOperator.Text; if (!suppressGridEvents) MarkDirty(); };
            cmbMainProfile.SelectedIndexChanged += delegate
            {
                if (suppressGridEvents || cmbMainProfile.SelectedIndex < 0) return;
                job.activeProfileId = job.profiles[cmbMainProfile.SelectedIndex].id;
                RefreshMeasure();
            };

            btnSecond = new Button { Text = "+ Create 2nd Reading", Location = new Point(8, 95), Size = new Size(146, 26), BackColor = Color.FromArgb(8, 145, 178), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Tag = "accent" };
            btnRename = new Button { Text = "Ganti Nama", Location = new Point(160, 95), Size = new Size(92, 26) };
            flpVariants = new FlowLayoutPanel { Location = new Point(258, 93), Size = new Size(962, 30), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, WrapContents = false, AutoScroll = true };
            btnSecond.Click += delegate
            {
                string prefix = IsEn ? "Shot " : "Tembakan ";
                var v = new VariantData { id = "v_" + DateTime.Now.Ticks, name = prefix + (job.variants.Count + 1), visible = true, values = Consts.EmptyValues() };
                job.variants.Add(v);
                activeVar = job.variants.Count - 1;
                activeCh = "C";
                RefreshMeasure();
            };
            btnRename.Click += delegate { RenameActiveVariant(); };

            int cx = 8;
            for (int i = 0; i < 4; i++)
            {
                string ch = Consts.CHANNELS[i];
                var b = new Button { Text = ch + " (0/22)", Location = new Point(cx, 126), Size = new Size(76, 26), FlatStyle = FlatStyle.Flat, Tag = "channel" };
                string cap = ch;
                b.Click += delegate { activeCh = cap; RefreshMeasure(); };
                chButtons[i] = b;
                top.Controls.Add(b);
                cx += 80;
            }
            btnSim = new Button { Text = "Simulasi 1 Titik", Location = new Point(cx + 8, 126), Size = new Size(116, 26) };
            btnClrCh = new Button { Text = "Kosongkan Channel", Location = new Point(cx + 130, 126), Size = new Size(128, 26) };
            lblKpiMeasure = new Label { Text = "", Location = new Point(cx + 268, 131), AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = Color.FromArgb(5, 150, 105) };
            btnSim.Click += delegate { SimulateOnePoint(); };
            btnClrCh.Click += delegate
            {
                string msg = IsEn
                    ? "Clear all 22 points for channel " + activeCh + "?"
                    : "Kosongkan semua 22 titik channel " + activeCh + "?";
                if (MessageBox.Show(msg, T("Peringatan", "Warning"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    job.variants[activeVar].values[activeCh].Clear();
                    RefreshMeasure();
                }
            };

            top.Controls.AddRange(new Control[] { grpMeta, btnSecond, btnRename, flpVariants, btnSim, btnClrCh, lblKpiMeasure });

            var split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 450, BorderStyle = BorderStyle.FixedSingle };
            dgvMeasure = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                EnableHeadersVisualStyles = false
            };
            // 4 columns only — NO separate Status column! PASS/WARN/FAIL colors the measurement cell directly.
            dgvMeasure.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Strip", ReadOnly = true, FillWeight = 22 });
            dgvMeasure.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Target", ReadOnly = true, FillWeight = 24 });
            dgvMeasure.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Terukur %", ReadOnly = false, FillWeight = 30 });
            dgvMeasure.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "HQ RIP ±", ReadOnly = true, FillWeight = 24 });
            dgvMeasure.CellEndEdit += DgvMeasure_CellEndEdit;
            dgvMeasure.CellClick += delegate(object sender, DataGridViewCellEventArgs e)
            {
                if (suppressGridEvents || e.RowIndex < 0 || e.RowIndex >= Consts.PATCHES.Length) return;
                activePatchIdx = e.RowIndex;
                UpdateActiveRowHighlight();
                SetStatus(T("Posisi scan berikutnya: ", "Next scan position: ") + activeCh + " " + Consts.PATCHES[activePatchIdx] + "%");
            };
            split.Panel1.Controls.Add(dgvMeasure);

            var rightOpts = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(4, 3, 4, 3) };
            chkSingleTarget = new CheckBox { Text = "Garis Target", Checked = true, AutoSize = true, Margin = new Padding(4, 4, 12, 4) };
            chkSingleAllCmyk = new CheckBox { Text = "Semua CMYK", Checked = false, AutoSize = true, Margin = new Padding(4, 4, 12, 4) };
            chkSingleDev = new CheckBox { Text = "Mode Deviasi Δ", Checked = false, AutoSize = true, Margin = new Padding(4, 4, 12, 4) };
            chkSingleTarget.CheckedChanged += delegate { RenderMeasureChart(); };
            chkSingleAllCmyk.CheckedChanged += delegate { RenderMeasureChart(); };
            chkSingleDev.CheckedChanged += delegate { RenderMeasureChart(); };
            rightOpts.Controls.AddRange(new Control[] { chkSingleTarget, chkSingleAllCmyk, chkSingleDev });

            var pastePanel = new Panel { Dock = DockStyle.Bottom, Height = 108, Padding = new Padding(6) };
            lblPasteTitle = new Label { Text = "Paste Log (dari Capture Tool / Komputer Lama):", Dock = DockStyle.Top, Height = 18, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            txtPaste = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical };
            btnParse = new Button { Text = "Masukkan Angka Berurutan", Dock = DockStyle.Bottom, Height = 26 };
            btnParse.Click += delegate { ParsePasteLog(); };
            pastePanel.Controls.Add(txtPaste);
            pastePanel.Controls.Add(btnParse);
            pastePanel.Controls.Add(lblPasteTitle);

            chartMeasure = new LineChartPanel { Dock = DockStyle.Fill, Title = "Grafik Tembakan Aktif" };
            split.Panel2.Controls.Add(chartMeasure);
            split.Panel2.Controls.Add(rightOpts);
            split.Panel2.Controls.Add(pastePanel);

            page.Controls.Add(split);
            page.Controls.Add(top);
            return page;
        }

        private TabPage BuildCompareTab()
        {
            var page = new TabPage("Perbandingan Kurva");
            var split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 470, BorderStyle = BorderStyle.FixedSingle };
            dgvCompare = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                BackgroundColor = Color.White,
                EnableHeadersVisualStyles = false
            };
            split.Panel1.Controls.Add(dgvCompare);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(6, 5, 6, 4) };
            lblCmpCh = new Label { Text = "Channel:", AutoSize = true, Margin = new Padding(2, 6, 2, 4) };
            cmbCmpCh = new ComboBox { Width = 58, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 3, 10, 4) };
            cmbCmpCh.Items.AddRange(Consts.CHANNELS);
            cmbCmpCh.SelectedIndex = 0;
            chkCmpTarget = new CheckBox { Text = "Garis Target", Checked = true, AutoSize = true, Margin = new Padding(2, 5, 10, 4) };
            chkCmpDev = new CheckBox { Text = "Mode Deviasi Δ", Checked = false, AutoSize = true, Margin = new Padding(2, 5, 10, 4) };
            cmbCmpCh.SelectedIndexChanged += delegate { cmpCh = cmbCmpCh.SelectedItem.ToString(); RefreshCompare(); };
            chkCmpTarget.CheckedChanged += delegate { RefreshCompare(); };
            chkCmpDev.CheckedChanged += delegate { RefreshCompare(); };
            flpCmpToggles = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(6, 0, 6, 4) };
            top.Controls.AddRange(new Control[] { lblCmpCh, cmbCmpCh, chkCmpTarget, chkCmpDev });

            chartCompare = new LineChartPanel { Dock = DockStyle.Fill, Title = "Perbandingan Kurva" };
            split.Panel2.Controls.Add(chartCompare);
            split.Panel2.Controls.Add(flpCmpToggles);
            split.Panel2.Controls.Add(top);
            page.Controls.Add(split);
            return page;
        }

        private TabPage BuildProfilesTab()
        {
            var page = new TabPage("Profil Bahan & Toleransi");
            var split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 210, Panel1MinSize = 160, BorderStyle = BorderStyle.FixedSingle };
            lstProfiles = new ListBox { Dock = DockStyle.Fill };
            lstProfiles.SelectedIndexChanged += delegate
            {
                if (suppressGridEvents || lstProfiles.SelectedIndex < 0) return;
                editProfIdx = lstProfiles.SelectedIndex;
                RefreshProfiles();
            };
            var leftBot = new Panel { Dock = DockStyle.Bottom, Height = 64, Padding = new Padding(6) };
            txtNewProfName = new TextBox { Dock = DockStyle.Top };
            btnAddP = new Button { Text = "+ Tambah Profil Bahan", Dock = DockStyle.Bottom, Height = 26 };
            btnAddP.Click += delegate
            {
                string nm = txtNewProfName.Text.Trim();
                if (nm.Length == 0) nm = (IsEn ? "Profile " : "Profil ") + (job.profiles.Count + 1);
                var p = new ProfileData { id = "p_" + DateTime.Now.Ticks, name = nm, passTol = 1.0, warnTol = 2.0, targets = Consts.DefaultTargets() };
                job.profiles.Add(p);
                editProfIdx = job.profiles.Count - 1;
                txtNewProfName.Clear();
                SaveGlobalProfiles();
                MarkDirty();
                RefreshProfiles();
            };
            leftBot.Controls.Add(txtNewProfName);
            leftBot.Controls.Add(btnAddP);
            split.Panel1.Controls.Add(lstProfiles);
            split.Panel1.Controls.Add(leftBot);

            var rTop = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(6, 6, 6, 6)
            };
            lblProfName = new Label { Text = "Nama:", AutoSize = true, Margin = new Padding(4, 7, 2, 4) };
            txtProfName = new TextBox { Width = 160, Margin = new Padding(2, 4, 10, 4) };
            var lblPassTol = new Label { Text = "PASS ±%:", AutoSize = true, Margin = new Padding(4, 7, 2, 4) };
            numPassTol = new NumericUpDown { Width = 58, DecimalPlaces = 1, Increment = 0.1M, Minimum = 0.1M, Maximum = 10M, Value = 1.0M, Margin = new Padding(2, 4, 10, 4) };
            var lblWarnTol = new Label { Text = "WARN ±%:", AutoSize = true, Margin = new Padding(4, 7, 2, 4) };
            numWarnTol = new NumericUpDown { Width = 58, DecimalPlaces = 1, Increment = 0.1M, Minimum = 0.1M, Maximum = 20M, Value = 2.0M, Margin = new Padding(2, 4, 10, 4) };
            btnUseP = new Button { Text = "Pakai di Job Aktif", Size = new Size(126, 26), Margin = new Padding(4, 3, 6, 4) };
            btnDelP = new Button { Text = "Hapus Profil", Size = new Size(102, 26), Margin = new Padding(0, 3, 10, 4) };

            lblProfCh = new Label { Text = "Channel:", AutoSize = true, Margin = new Padding(4, 7, 2, 4) };
            cmbProfCh = new ComboBox { Width = 56, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 4, 10, 4) };
            cmbProfCh.Items.AddRange(Consts.CHANNELS);
            cmbProfCh.SelectedIndex = 0;
            btnCopyAll = new Button { Text = "Salin ke Semua CMYK", Size = new Size(146, 26), Margin = new Padding(2, 3, 6, 4) };
            btnResetLin = new Button { Text = "Reset Channel ke Linear", Size = new Size(158, 26), Margin = new Padding(0, 3, 6, 4) };
            rTop.Controls.AddRange(new Control[] { lblProfName, txtProfName, lblPassTol, numPassTol, lblWarnTol, numWarnTol, btnUseP, btnDelP, lblProfCh, cmbProfCh, btnCopyAll, btnResetLin });

            txtProfName.TextChanged += delegate { if (!suppressGridEvents && editProfIdx < job.profiles.Count) { job.profiles[editProfIdx].name = txtProfName.Text; SaveGlobalProfiles(); MarkDirty(); } };
            numPassTol.ValueChanged += delegate { if (!suppressGridEvents && editProfIdx < job.profiles.Count) { job.profiles[editProfIdx].passTol = (double)numPassTol.Value; SaveGlobalProfiles(); MarkDirty(); } };
            numWarnTol.ValueChanged += delegate { if (!suppressGridEvents && editProfIdx < job.profiles.Count) { job.profiles[editProfIdx].warnTol = (double)numWarnTol.Value; SaveGlobalProfiles(); MarkDirty(); } };
            cmbProfCh.SelectedIndexChanged += delegate { if (!suppressGridEvents) { profCh = cmbProfCh.SelectedItem.ToString(); RefreshProfiles(); } };
            btnUseP.Click += delegate
            {
                if (editProfIdx < job.profiles.Count)
                {
                    job.activeProfileId = job.profiles[editProfIdx].id;
                    SetStatus(T("Profil aktif diganti ke: ", "Active profile changed to: ") + job.profiles[editProfIdx].name);
                }
            };
            btnDelP.Click += delegate
            {
                if (job.profiles.Count <= 1) { MessageBox.Show(T("Minimal harus ada 1 profil bahan.", "At least 1 material profile is required.")); return; }
                string q = IsEn
                    ? "Delete profile \"" + job.profiles[editProfIdx].name + "\"?"
                    : "Hapus profil \"" + job.profiles[editProfIdx].name + "\"?";
                if (MessageBox.Show(q, T("Peringatan", "Warning"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    job.profiles.RemoveAt(editProfIdx);
                    editProfIdx = 0;
                    job.activeProfileId = job.profiles[0].id;
                    SaveGlobalProfiles();
                    MarkDirty();
                    RefreshProfiles();
                }
            };
            btnCopyAll.Click += delegate
            {
                var p = job.profiles[editProfIdx];
                var src = new Dictionary<string, double>(p.targets[profCh]);
                foreach (string c in Consts.CHANNELS) p.targets[c] = new Dictionary<string, double>(src);
                SaveGlobalProfiles();
                MarkDirty();
                SetStatus(IsEn
                    ? "Channel " + profCh + " targets copied to C, M, Y, K."
                    : "Target channel " + profCh + " disalin ke C, M, Y, K.");
            };
            btnResetLin.Click += delegate
            {
                job.profiles[editProfIdx].targets[profCh] = Consts.LinearMap();
                SaveGlobalProfiles();
                MarkDirty();
                RefreshProfiles();
            };



            dgvProfTargets = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                EnableHeadersVisualStyles = false
            };
            dgvProfTargets.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Titik Profil (17 langkah)", ReadOnly = true });
            dgvProfTargets.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Target %", ReadOnly = false });
            dgvProfTargets.CellEndEdit += delegate(object sender, DataGridViewCellEventArgs e)
            {
                if (suppressGridEvents || e.RowIndex < 0) return;
                object raw = dgvProfTargets.Rows[e.RowIndex].Cells[1].Value;
                double v;
                if (raw != null && double.TryParse(raw.ToString().Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out v))
                {
                    if (v >= 0 && v <= 100)
                    {
                        job.profiles[editProfIdx].targets[profCh][Consts.PROFILE_STEPS[e.RowIndex].ToString()] = Math.Round(v, 2);
                        SaveGlobalProfiles();
                        MarkDirty();
                        this.BeginInvoke(new Action(delegate { RefreshProfiles(); }));
                    }
                }
            };

            split.Panel2.Controls.Add(dgvProfTargets);
            split.Panel2.Controls.Add(rTop);
            page.Controls.Add(split);
            return page;
        }

        private TabPage BuildSummaryTab()
        {
            var page = new TabPage("Summary Rekap");
            var top = new Panel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(4) };
            var sumRow1 = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
            var sumRow2 = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
            btnImp = new Button { Text = "Import Banyak File (.icpjob.json)", Size = new Size(215, 28), BackColor = Color.FromArgb(8, 145, 178), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Tag = "accent", Margin = new Padding(4, 4, 6, 4) };
            btnAddCur = new Button { Text = "+ Masukkan Job Aktif", Size = new Size(155, 28), Margin = new Padding(0, 4, 6, 4) };
            btnClrSum = new Button { Text = "Kosongkan Rekap", Size = new Size(125, 28), Margin = new Padding(0, 4, 6, 4) };
            btnImp.Click += delegate { ImportSummaryFiles(); };
            btnAddCur.Click += delegate
            {
                string nm = Consts.SuggestFileName(job.jobName, job.designCode, "icpjob.json");
                string cloneJson = serializer.Serialize(job);
                JobData clone = serializer.Deserialize<JobData>(cloneJson);
                summaryJobs.Add(new SummaryItem { FileName = nm, Job = clone });
                RefreshSummary();
            };
            btnClrSum.Click += delegate
            {
                if (summaryJobs.Count > 0 && MessageBox.Show(T("Kosongkan semua rekap?", "Clear all summary items?"), T("Peringatan", "Warning"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    summaryJobs.Clear();
                    RefreshSummary();
                }
            };

            rbYear = new RadioButton { Text = "1 Tahun", Checked = true, AutoSize = true, Margin = new Padding(4, 6, 8, 4) };
            rbMonth = new RadioButton { Text = "1 Bulan", AutoSize = true, Margin = new Padding(4, 6, 8, 4) };
            rbRange = new RadioButton { Text = "Rentang Tanggal", AutoSize = true, Margin = new Padding(4, 6, 12, 4) };
            numSumYear = new NumericUpDown { Width = 68, Minimum = 2000, Maximum = 2100, Value = DateTime.Today.Year, Margin = new Padding(2, 4, 6, 4) };
            cmbSumMonth = new ComboBox { Width = 66, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 4, 6, 4) };
            cmbSumMonth.Items.AddRange(Consts.MONTHS_SHORT_ID);
            cmbSumMonth.SelectedIndex = DateTime.Today.Month - 1;
            dtpSumStart = new DateTimePicker { Width = 100, Format = DateTimePickerFormat.Short, Visible = false, Margin = new Padding(2, 4, 6, 4) };
            dtpSumEnd = new DateTimePicker { Width = 100, Format = DateTimePickerFormat.Short, Visible = false, Margin = new Padding(2, 4, 10, 4) };
            cmbSumCh = new ComboBox { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 4, 6, 4) };
            cmbSumCh.Items.AddRange(new object[] { "Semua CMYK", "C", "M", "Y", "K" });
            cmbSumCh.SelectedIndex = 0;

            EventHandler ev = delegate { if (!suppressSettingEvents) RefreshSummary(); };
            rbYear.CheckedChanged += ev; rbMonth.CheckedChanged += ev; rbRange.CheckedChanged += ev;
            numSumYear.ValueChanged += ev; cmbSumMonth.SelectedIndexChanged += ev;
            dtpSumStart.ValueChanged += ev; dtpSumEnd.ValueChanged += ev;
            cmbSumCh.SelectedIndexChanged += delegate
            {
                if (suppressSettingEvents) return;
                sumCh = cmbSumCh.SelectedIndex == 0 ? "ALL" : cmbSumCh.SelectedItem.ToString();
                RefreshSummary();
            };

            lblSumKpi = new Label { Text = "", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 2, 4, 4), Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = Color.FromArgb(5, 150, 105) };
            sumRow1.Controls.AddRange(new Control[] { btnImp, btnAddCur, btnClrSum });
            sumRow2.Controls.AddRange(new Control[] { rbYear, rbMonth, rbRange, numSumYear, cmbSumMonth, dtpSumStart, dtpSumEnd, cmbSumCh });
            top.Controls.Add(lblSumKpi);
            top.Controls.Add(sumRow2);
            top.Controls.Add(sumRow1);

            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 260 };
            chartSummary = new BarChartPanel { Dock = DockStyle.Fill, Title = "Tren % PASS" };
            dgvSummary = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                EnableHeadersVisualStyles = false
            };
            dgvSummary.Columns.Add("tgl", "Tanggal");
            dgvSummary.Columns.Add("job", "Nama Job");
            dgvSummary.Columns.Add("kode", "Kode Design");
            dgvSummary.Columns.Add("op", "Operator");
            dgvSummary.Columns.Add("pts", "Titik");
            dgvSummary.Columns.Add("pass", "% PASS");
            dgvSummary.Columns.Add("avg", "Avg |Δ|");
            split.Panel1.Controls.Add(chartSummary);
            split.Panel2.Controls.Add(dgvSummary);

            page.Controls.Add(split);
            page.Controls.Add(top);
            return page;
        }

        private TabPage BuildSerialTab()
        {
            var page = new TabPage("Port Serial (RS-232)");
            var top = new Panel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6) };
            var serRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
            btnRefPorts = new Button { Text = "Refresh COM", Size = new Size(98, 28), Margin = new Padding(2, 4, 6, 4) };
            cmbPorts = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 6, 10, 4) };
            lblBaud = new Label { Text = "Baud:", AutoSize = true, Margin = new Padding(2, 9, 2, 4) };
            cmbBaud = new ComboBox { Width = 88, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 6, 10, 4) };
            cmbBaud.Items.AddRange(new object[] { "9600", "19200", "38400", "57600", "115200" });
            cmbBaud.SelectedItem = "115200";
            btnConnect = new Button { Text = "Hubungkan", Size = new Size(98, 28), BackColor = Color.FromArgb(5, 150, 105), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Tag = "accent", Margin = new Padding(2, 4, 6, 4) };
            btnDisconnect = new Button { Text = "Putuskan", Size = new Size(98, 28), Enabled = false, Margin = new Padding(2, 4, 6, 4) };
            lblExportDir = new Label { Text = "", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4, 2, 4, 4), ForeColor = Color.DimGray, Tag = "muted" };

            btnRefPorts.Click += delegate { RefreshPorts(); };
            btnConnect.Click += delegate { ConnectSerial(); };
            btnDisconnect.Click += delegate { DisconnectSerial(); };
            serRow.Controls.AddRange(new Control[] { btnRefPorts, cmbPorts, lblBaud, cmbBaud, btnConnect, btnDisconnect });
            top.Controls.Add(lblExportDir);
            top.Controls.Add(serRow);

            txtSerialLog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(15, 23, 42), ForeColor = Color.FromArgb(167, 243, 208), Font = new Font("Consolas", 9f), Tag = "console" };
            page.Controls.Add(txtSerialLog);
            page.Controls.Add(top);
            return page;
        }

        private TabPage BuildSettingsTab()
        {
            var page = new TabPage("Pengaturan");
            page.Padding = new Padding(20);

            grpLang = new GroupBox { Text = "Bahasa / Language", Location = new Point(20, 20), Size = new Size(360, 96) };
            rbLangId = new RadioButton { Text = "Bahasa Indonesia", Location = new Point(18, 30), AutoSize = true, Checked = (settings.lang == "id") };
            rbLangEn = new RadioButton { Text = "English", Location = new Point(18, 58), AutoSize = true, Checked = (settings.lang == "en") };
            grpLang.Controls.AddRange(new Control[] { rbLangId, rbLangEn });

            grpTheme = new GroupBox { Text = "Tampilan / Theme", Location = new Point(20, 132), Size = new Size(360, 96) };
            rbThemeLight = new RadioButton { Text = "Mode Terang (Light Mode)", Location = new Point(18, 30), AutoSize = true, Checked = (settings.theme == "light") };
            rbThemeDark = new RadioButton { Text = "Mode Gelap (Dark Mode)", Location = new Point(18, 58), AutoSize = true, Checked = (settings.theme == "dark") };
            grpTheme.Controls.AddRange(new Control[] { rbThemeLight, rbThemeDark });

            grpHqRip = new GroupBox { Text = "Koreksi HQ RIP", Location = new Point(400, 20), Size = new Size(420, 208) };
            rbHqInvert = new RadioButton { Text = "Terbalik (Actual < Target → HQ -)", Location = new Point(18, 30), AutoSize = true, Checked = settings.hqInvert };
            rbHqNormal = new RadioButton { Text = "Normal (Actual < Target → HQ +)", Location = new Point(18, 58), AutoSize = true, Checked = !settings.hqInvert };
            lblHqGain = new Label { Text = "Sensitivitas / Gain (k):", Location = new Point(18, 98), AutoSize = true };
            numHqGain = new NumericUpDown
            {
                Location = new Point(195, 95),
                Width = 78,
                DecimalPlaces = 2,
                Increment = 0.1M,
                Minimum = 0.1M,
                Maximum = 10.0M,
                Value = (decimal)Math.Max(0.1, Math.Min(10.0, settings.hqGain))
            };
            lblHqFormula = new Label
            {
                Text = "",
                Location = new Point(18, 134),
                Size = new Size(384, 62),
                Tag = "muted"
            };
            grpHqRip.Controls.AddRange(new Control[] { rbHqInvert, rbHqNormal, lblHqGain, numHqGain, lblHqFormula });

            chkSoundEnabled = new CheckBox
            {
                Text = "Suara Beep Scan (PASS / WARN / FAIL / Selesai 22 Titik)",
                Location = new Point(20, 242),
                AutoSize = true,
                Checked = settings.soundEnabled
            };

            lblSettingsNote = new Label
            {
                Text = "",
                Location = new Point(20, 272),
                Size = new Size(760, 48),
                Tag = "muted"
            };

            EventHandler langChanged = delegate
            {
                if (suppressSettingEvents) return;
                settings.lang = rbLangEn.Checked ? "en" : "id";
                settings.Save();
                ApplyLanguage();
                RefreshAll();
            };
            EventHandler themeChanged = delegate
            {
                if (suppressSettingEvents) return;
                settings.theme = rbThemeDark.Checked ? "dark" : "light";
                settings.Save();
                ApplyTheme();
                RefreshAll();
            };
            EventHandler hqChanged = delegate
            {
                if (suppressSettingEvents) return;
                settings.hqInvert = rbHqInvert.Checked;
                settings.hqGain = (double)numHqGain.Value;
                settings.Save();
                UpdateHqFormulaLabel();
                RefreshMeasure();
            };
            rbLangId.CheckedChanged += langChanged;
            rbLangEn.CheckedChanged += langChanged;
            rbThemeLight.CheckedChanged += themeChanged;
            rbThemeDark.CheckedChanged += themeChanged;
            rbHqInvert.CheckedChanged += hqChanged;
            rbHqNormal.CheckedChanged += hqChanged;
            numHqGain.ValueChanged += hqChanged;
            chkSoundEnabled.CheckedChanged += delegate
            {
                if (suppressSettingEvents) return;
                settings.soundEnabled = chkSoundEnabled.Checked;
                settings.Save();
            };

            var setFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, Padding = new Padding(10) };
            var leftCol = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
            grpLang.Margin = new Padding(6);
            grpTheme.Margin = new Padding(6);
            grpHqRip.Margin = new Padding(6);
            chkSoundEnabled.Margin = new Padding(12, 8, 6, 4);
            lblSettingsNote.Margin = new Padding(12, 4, 6, 12);
            leftCol.Controls.Add(grpLang);
            leftCol.Controls.Add(grpTheme);
            setFlow.Controls.Add(leftCol);
            setFlow.Controls.Add(grpHqRip);
            setFlow.Controls.Add(chkSoundEnabled);
            setFlow.Controls.Add(lblSettingsNote);
            page.Controls.Add(setFlow);
            return page;
        }

        private void ApplyTheme()
        {
            bool dark = IsDark;
            Color bg = dark ? Color.FromArgb(15, 23, 42) : SystemColors.Control;
            Color surface = dark ? Color.FromArgb(30, 41, 59) : Color.White;
            Color fg = dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
            Color muted = dark ? Color.FromArgb(148, 163, 184) : Color.DimGray;
            Color gridBg = dark ? Color.FromArgb(30, 41, 59) : Color.White;
            Color gridLine = dark ? Color.FromArgb(51, 65, 85) : Color.FromArgb(226, 232, 240);
            Color hdrBg = dark ? Color.FromArgb(15, 23, 42) : Color.FromArgb(241, 245, 249);
            Color hdrFg = dark ? Color.FromArgb(226, 232, 240) : Color.FromArgb(15, 23, 42);
            Color btnBg = dark ? Color.FromArgb(51, 65, 85) : Color.FromArgb(241, 245, 249);
            Color btnFg = dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
            Color selBg = dark ? Color.FromArgb(51, 65, 85) : Color.FromArgb(224, 242, 254);

            this.BackColor = bg;
            this.ForeColor = fg;

            topPanel.BackColor = dark ? Color.FromArgb(2, 6, 23) : Color.FromArgb(15, 23, 42);
            statusPanel.BackColor = dark ? Color.FromArgb(2, 6, 23) : Color.FromArgb(241, 245, 249);
            lblStatusBar.ForeColor = dark ? Color.FromArgb(203, 213, 225) : Color.FromArgb(51, 65, 85);

            foreach (TabPage tp in tabs.TabPages)
            {
                tp.BackColor = bg;
                tp.ForeColor = fg;
                StyleTree(tp, bg, surface, fg, muted, gridBg, gridLine, hdrBg, hdrFg, btnBg, btnFg, selBg);
            }

            chartMeasure.DarkMode = dark;
            chartMeasure.BackColor = surface;
            chartCompare.DarkMode = dark;
            chartCompare.BackColor = surface;
            chartSummary.DarkMode = dark;
            chartSummary.BackColor = surface;
            chartMeasure.Invalidate();
            chartCompare.Invalidate();
            chartSummary.Invalidate();

            lblKpiMeasure.ForeColor = dark ? Color.FromArgb(110, 231, 183) : Color.FromArgb(5, 150, 105);
            lblSumKpi.ForeColor = dark ? Color.FromArgb(110, 231, 183) : Color.FromArgb(5, 150, 105);
        }

        private void StyleTree(Control parent, Color bg, Color surface, Color fg, Color muted,
            Color gridBg, Color gridLine, Color hdrBg, Color hdrFg, Color btnBg, Color btnFg, Color selBg)
        {
            foreach (Control c in parent.Controls)
            {
                string tag = c.Tag as string;
                if (tag == "console" || tag == "accent" || tag == "channel")
                {
                    continue;
                }
                if (c is DataGridView)
                {
                    var g = (DataGridView)c;
                    g.BackgroundColor = gridBg;
                    g.GridColor = gridLine;
                    g.EnableHeadersVisualStyles = false;
                    g.ColumnHeadersDefaultCellStyle.BackColor = hdrBg;
                    g.ColumnHeadersDefaultCellStyle.ForeColor = hdrFg;
                    g.ColumnHeadersDefaultCellStyle.SelectionBackColor = hdrBg;
                    g.ColumnHeadersDefaultCellStyle.SelectionForeColor = hdrFg;
                    g.DefaultCellStyle.BackColor = surface;
                    g.DefaultCellStyle.ForeColor = fg;
                    g.DefaultCellStyle.SelectionBackColor = selBg;
                    g.DefaultCellStyle.SelectionForeColor = fg;
                }
                else if (c is TextBox || c is ComboBox || c is NumericUpDown || c is ListBox)
                {
                    c.BackColor = surface;
                    c.ForeColor = fg;
                }
                else if (c is Button)
                {
                    var b = (Button)c;
                    b.BackColor = btnBg;
                    b.ForeColor = btnFg;
                    b.FlatStyle = FlatStyle.Flat;
                    b.FlatAppearance.BorderColor = IsDark ? Color.FromArgb(71, 85, 105) : Color.FromArgb(203, 213, 225);
                }
                else if (c is Label)
                {
                    c.ForeColor = (tag == "muted") ? muted : fg;
                }
                else if (c is GroupBox || c is CheckBox || c is RadioButton)
                {
                    c.ForeColor = fg;
                }
                else if (c is Panel || c is SplitContainer || c is FlowLayoutPanel)
                {
                    c.BackColor = bg;
                    c.ForeColor = fg;
                }

                if (c.HasChildren)
                {
                    StyleTree(c, bg, surface, fg, muted, gridBg, gridLine, hdrBg, hdrFg, btnBg, btnFg, selBg);
                }
            }
        }

        private void ApplyLanguage()
        {
            suppressSettingEvents = true;

            btnSave.Text = T("Save As Job", "Save As Job");
            btnOpen.Text = T("Buka File Job", "Open Job File");
            btnOpenSettings.Text = T("Pengaturan", "Settings");
            UpdateConnStatusLabel();

            tabMeasure.Text = T("Pengukuran", "Measurement");
            tabCompare.Text = T("Perbandingan Kurva", "Curve Comparison");
            tabProfiles.Text = T("Profil Bahan & Toleransi", "Material Profiles");
            tabSummary.Text = T("Summary Rekap", "Summary Report");
            tabSerial.Text = T("Port Serial (RS-232)", "Serial Port (RS-232)");
            tabSettings.Text = T("Pengaturan", "Settings");

            // Measure tab
            grpMeta.Text = T("Data Job && Mesin", "Job && Machine Info");
            lblMetaJob.Text = T("Nama Job:", "Job Name:");
            lblMetaCode.Text = T("Kode Design:", "Design Code:");
            lblMetaDate.Text = T("Tanggal:", "Date:");
            lblMetaSpeed.Text = T("Speed:", "Speed:");
            lblMetaCounter.Text = T("Counter:", "Counter:");
            lblMetaOp.Text = T("Operator:", "Operator:");
            lblMetaProf.Text = T("Profil:", "Profile:");
            btnRename.Text = T("Ganti Nama", "Rename");
            btnSim.Text = T("Simulasi 1 Titik", "Simulate 1 Point");
            btnClrCh.Text = T("Kosongkan Channel", "Clear Channel");
            dgvMeasure.Columns[0].HeaderText = "Strip";
            dgvMeasure.Columns[1].HeaderText = "Target";
            dgvMeasure.Columns[2].HeaderText = T("Terukur %", "Measured %");
            dgvMeasure.Columns[3].HeaderText = "HQ RIP ±";
            chkSingleTarget.Text = T("Garis Target", "Target Line");
            chkSingleAllCmyk.Text = T("Semua CMYK", "All CMYK");
            chkSingleDev.Text = T("Mode Deviasi Δ", "Deviation Δ Mode");
            lblPasteTitle.Text = T("Paste Log (dari Capture Tool / Komputer Lama):", "Paste Log (from Capture Tool / Legacy PC):");
            btnParse.Text = T("Masukkan Angka Berurutan", "Insert Sequential Values");

            // Compare tab
            lblCmpCh.Text = "Channel:";
            chkCmpTarget.Text = T("Garis Target", "Target Line");
            chkCmpDev.Text = T("Mode Deviasi Δ", "Deviation Δ Mode");

            // Profiles tab
            btnAddP.Text = T("+ Tambah Profil Bahan", "+ Add Material Profile");
            lblProfName.Text = T("Nama:", "Name:");
            btnUseP.Text = T("Pakai di Job Aktif", "Use in Active Job");
            btnDelP.Text = T("Hapus Profil", "Delete Profile");
            lblProfCh.Text = "Channel:";
            btnCopyAll.Text = T("Salin ke Semua CMYK", "Copy to All CMYK");
            btnResetLin.Text = T("Reset Channel ke Linear", "Reset Channel to Linear");
            dgvProfTargets.Columns[0].HeaderText = T("Titik Profil (17 langkah)", "Profile Step (17 steps)");
            dgvProfTargets.Columns[1].HeaderText = "Target %";

            // Summary tab
            btnImp.Text = T("Import Banyak File (.icpjob.json)", "Import Multiple (.icpjob.json)");
            btnAddCur.Text = T("+ Masukkan Job Aktif", "+ Add Active Job");
            btnClrSum.Text = T("Kosongkan Rekap", "Clear Summary");
            rbYear.Text = T("1 Tahun", "1 Year");
            rbMonth.Text = T("1 Bulan", "1 Month");
            rbRange.Text = T("Rentang Tanggal", "Date Range");
            int prevMonth = cmbSumMonth.SelectedIndex;
            cmbSumMonth.Items.Clear();
            cmbSumMonth.Items.AddRange(IsEn ? Consts.MONTHS_SHORT_EN : Consts.MONTHS_SHORT_ID);
            cmbSumMonth.SelectedIndex = Math.Max(0, prevMonth);
            int prevSumCh = cmbSumCh.SelectedIndex;
            cmbSumCh.Items.Clear();
            cmbSumCh.Items.AddRange(new object[] { T("Semua CMYK", "All CMYK"), "C", "M", "Y", "K" });
            cmbSumCh.SelectedIndex = Math.Max(0, prevSumCh);
            dgvSummary.Columns[0].HeaderText = T("Tanggal", "Date");
            dgvSummary.Columns[1].HeaderText = T("Nama Job", "Job Name");
            dgvSummary.Columns[2].HeaderText = T("Kode Design", "Design Code");
            dgvSummary.Columns[3].HeaderText = "Operator";
            dgvSummary.Columns[4].HeaderText = T("Titik", "Points");
            dgvSummary.Columns[5].HeaderText = "% PASS";
            dgvSummary.Columns[6].HeaderText = "Avg |Δ|";

            // Serial tab
            btnRefPorts.Text = T("Refresh COM", "Refresh COM");
            lblBaud.Text = "Baud:";
            btnConnect.Text = T("Hubungkan", "Connect");
            btnDisconnect.Text = T("Putuskan", "Disconnect");
            UpdateExportDirLabel();

            // Settings tab
            grpLang.Text = T("Bahasa / Language", "Language / Bahasa");
            rbLangId.Text = "Bahasa Indonesia";
            rbLangEn.Text = "English";
            rbLangId.Checked = (settings.lang == "id");
            rbLangEn.Checked = (settings.lang == "en");
            grpTheme.Text = T("Tampilan / Theme", "Theme / Appearance");
            rbThemeLight.Text = T("Mode Terang (Light Mode)", "Light Mode");
            rbThemeDark.Text = T("Mode Gelap (Dark Mode)", "Dark Mode");
            rbThemeLight.Checked = (settings.theme == "light");
            rbThemeDark.Checked = (settings.theme == "dark");
            grpHqRip.Text = T("Koreksi HQ RIP (Rumus Kolom HQ RIP ±)", "HQ RIP Correction (HQ RIP ± Column)");
            rbHqInvert.Text = T("Terbalik (Actual < Target → HQ −)", "Inverted (Actual < Target → HQ −)");
            rbHqNormal.Text = T("Normal (Actual < Target → HQ +)", "Normal (Actual < Target → HQ +)");
            lblHqGain.Text = T("Sensitivitas / Gain (k):", "Sensitivity / Gain (k):");
            rbHqInvert.Checked = settings.hqInvert;
            rbHqNormal.Checked = !settings.hqInvert;
            numHqGain.Value = (decimal)Math.Max(0.1, Math.Min(10.0, settings.hqGain));
            UpdateHqFormulaLabel();
            if (chkSoundEnabled != null)
            {
                chkSoundEnabled.Text = T(
                    "Suara Beep Scan (PASS / WARN / FAIL / Selesai 22 Titik)",
                    "Scan Beep Sound (PASS / WARN / FAIL / 22-Point Complete)");
                chkSoundEnabled.Checked = settings.soundEnabled;
            }
            lblSettingsNote.Text = T(
                "Pengaturan, profil bahan global (profiles.json), dan auto-save sesi tersimpan otomatis di komputer ini.\nStatus PASS / WARN / FAIL ditampilkan langsung pada warna kotak kolom Terukur %.",
                "Settings, global material profiles (profiles.json), and session auto-save are stored automatically on this PC.\nPASS / WARN / FAIL status is shown directly via the Measured % cell color.");

            if (string.IsNullOrEmpty(lblStatusBar.Text) || lblStatusBar.Text.StartsWith("Siap") || lblStatusBar.Text.StartsWith("Ready"))
                SetStatus(T("Siap. Pilih port COM RS-232 atau isi manual.", "Ready. Select RS-232 COM port or enter manually."));

            suppressSettingEvents = false;
        }

        private void UpdateConnStatusLabel()
        {
            if (lblConnStatus == null) return;
            if (serialPort != null && serialPort.IsOpen)
            {
                lblConnStatus.Text = T("● Terhubung (", "● Connected (") + serialPort.PortName + " @ " + serialPort.BaudRate + ")";
                lblConnStatus.ForeColor = Color.LightGreen;
            }
            else
            {
                lblConnStatus.Text = T("● Serial Belum Terhubung", "● Serial Disconnected");
                lblConnStatus.ForeColor = Color.LightGray;
            }
        }

        private void UpdateHqFormulaLabel()
        {
            if (lblHqFormula == null) return;
            string g = settings.hqGain.ToString("0.00", CultureInfo.InvariantCulture);
            if (settings.hqInvert)
            {
                lblHqFormula.Text = T(
                    "Rumus: ΔHQ = (Terukur − Target) / " + g + "\nContoh: Terukur 49%, Target 50% → HQ RIP " + (-1.0 / settings.hqGain).ToString("+0.00;-0.00;0.00") + "%\n(Isi k = |ΔActual ÷ ΔHQ|. Mis. turun 0,5 di HQ → naik 1% → k = 2,00)",
                    "Formula: ΔHQ = (Measured − Target) / " + g + "\nExample: Measured 49%, Target 50% → HQ RIP " + (-1.0 / settings.hqGain).ToString("+0.00;-0.00;0.00") + "%\n(Set k = |ΔActual ÷ ΔHQ|. E.g. −0.5 in HQ → +1% actual → k = 2.00)");
            }
            else
            {
                lblHqFormula.Text = T(
                    "Rumus: ΔHQ = (Target − Terukur) / " + g + "\nContoh: Terukur 49%, Target 50% → HQ RIP " + (1.0 / settings.hqGain).ToString("+0.00;-0.00;0.00") + "%\n(Isi k = |ΔActual ÷ ΔHQ|. Default normal = 1,00)",
                    "Formula: ΔHQ = (Target − Measured) / " + g + "\nExample: Measured 49%, Target 50% → HQ RIP " + (1.0 / settings.hqGain).ToString("+0.00;-0.00;0.00") + "%\n(Set k = |ΔActual ÷ ΔHQ|. Normal default = 1.00)");
            }
        }

        private void UpdateExportDirLabel()
        {
            if (lblExportDir != null)
                lblExportDir.Text = T("Folder export otomatis: ", "Default export folder: ") + Consts.DefaultExportDir(job.jobDate);
        }

        private void RefreshAll()
        {
            RefreshMeasure();
            RefreshCompare();
            RefreshProfiles();
            RefreshSummary();
        }

        private void RefreshMeasure()
        {
            job.EnsureValid();
            if (activeVar >= job.variants.Count) activeVar = 0;

            bool dark = IsDark;
            Color surface = dark ? Color.FromArgb(30, 41, 59) : Color.White;
            Color fg = dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
            Color selBg = dark ? Color.FromArgb(51, 65, 85) : Color.FromArgb(224, 242, 254);

            suppressGridEvents = true;
            cmbMainProfile.Items.Clear();
            int selP = 0;
            for (int i = 0; i < job.profiles.Count; i++)
            {
                cmbMainProfile.Items.Add(job.profiles[i].name);
                if (job.profiles[i].id == job.activeProfileId) selP = i;
            }
            cmbMainProfile.SelectedIndex = selP;
            DateTime dt;
            if (DateTime.TryParseExact(job.jobDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                dtpJobDate.Value = dt;
            txtJobName.Text = job.jobName;
            txtDesignCode.Text = job.designCode;
            txtSpeed.Text = job.machineSpeed;
            txtCounter.Text = job.machineCounter;
            txtOperator.Text = job.operatorName;

            flpVariants.Controls.Clear();
            for (int i = 0; i < job.variants.Count; i++)
            {
                int idx = i;
                var b = new Button
                {
                    Text = job.variants[i].name,
                    AutoSize = true,
                    Height = 25,
                    FlatStyle = FlatStyle.Flat,
                    Tag = "accent",
                    BackColor = (i == activeVar) ? Color.FromArgb(8, 145, 178) : surface,
                    ForeColor = (i == activeVar) ? Color.White : fg
                };
                b.Click += delegate { activeVar = idx; RefreshMeasure(); };
                flpVariants.Controls.Add(b);
                if (job.variants.Count > 1)
                {
                    var bx = new Button
                    {
                        Text = "×",
                        Size = new Size(24, 25),
                        FlatStyle = FlatStyle.Flat,
                        Tag = "accent",
                        BackColor = surface,
                        ForeColor = dark ? Color.FromArgb(248, 113, 113) : Color.Crimson
                    };
                    bx.Click += delegate
                    {
                        string q = IsEn
                            ? "Delete reading \"" + job.variants[idx].name + "\"?"
                            : "Hapus tembakan \"" + job.variants[idx].name + "\"?";
                        if (MessageBox.Show(q, T("Peringatan", "Warning"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                        {
                            job.variants.RemoveAt(idx);
                            activeVar = Math.Max(0, Math.Min(activeVar, job.variants.Count - 1));
                            RefreshMeasure();
                        }
                    };
                    flpVariants.Controls.Add(bx);
                }
            }

            var v = job.variants[activeVar];
            for (int i = 0; i < 4; i++)
            {
                string c = Consts.CHANNELS[i];
                int cnt = v.values[c].Count;
                chButtons[i].Text = c + " (" + cnt + "/22)";
                bool act = (c == activeCh);
                Color cc = Consts.ChannelColor(c, dark);
                chButtons[i].BackColor = act ? cc : surface;
                chButtons[i].ForeColor = act ? (dark && c == "K" ? Color.FromArgb(15, 23, 42) : (dark && c == "Y" ? Color.FromArgb(15, 23, 42) : Color.White)) : cc;
                chButtons[i].FlatAppearance.BorderColor = cc;
            }

            var prof = job.GetActiveProfile();
            var map = v.values[activeCh];
            dgvMeasure.Rows.Clear();
            int passC = 0, warnC = 0, failC = 0;
            foreach (int p in Consts.PATCHES)
            {
                double tgt = prof.GetTarget(activeCh, p);
                string tLbl = (Array.IndexOf(Consts.PROFILE_STEPS, p) >= 0 ? "" : "~") + tgt.ToString("0.00", CultureInfo.InvariantCulture) + "%";
                double val;
                string vStr = "", dStr = "—";
                Color cellBg = surface;
                Color cellFg = fg;
                Color cellSelBg = selBg;
                Color deltaFg = dark ? Color.FromArgb(148, 163, 184) : Color.DimGray;
                bool boldDelta = false;
                if (map.TryGetValue(p.ToString(), out val))
                {
                    vStr = val.ToString("0.00", CultureInfo.InvariantCulture);
                    double dev = val - tgt;
                    double gain = (settings.hqGain >= 0.1) ? settings.hqGain : 1.0;
                    double hqCorr = settings.hqInvert ? (dev / gain) : (-dev / gain);
                    dStr = hqCorr.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + "%";
                    double abs = Math.Abs(dev);
                    if (abs <= prof.passTol)
                    {
                        passC++;
                        cellBg = dark ? Color.FromArgb(20, 83, 45) : Color.FromArgb(220, 252, 231);
                        cellFg = dark ? Color.FromArgb(187, 247, 208) : Color.FromArgb(22, 101, 52);
                        cellSelBg = dark ? Color.FromArgb(22, 101, 52) : Color.FromArgb(187, 247, 208);
                        deltaFg = dark ? Color.FromArgb(110, 231, 183) : Color.FromArgb(5, 150, 105);
                    }
                    else if (abs <= prof.warnTol)
                    {
                        warnC++;
                        cellBg = dark ? Color.FromArgb(120, 53, 15) : Color.FromArgb(254, 243, 199);
                        cellFg = dark ? Color.FromArgb(253, 230, 138) : Color.FromArgb(146, 64, 14);
                        cellSelBg = dark ? Color.FromArgb(146, 64, 14) : Color.FromArgb(253, 230, 138);
                        deltaFg = dark ? Color.FromArgb(251, 191, 36) : Color.FromArgb(217, 119, 6);
                    }
                    else
                    {
                        failC++;
                        cellBg = dark ? Color.FromArgb(153, 27, 27) : Color.FromArgb(254, 202, 202);
                        cellFg = dark ? Color.FromArgb(254, 226, 226) : Color.FromArgb(153, 27, 27);
                        cellSelBg = dark ? Color.FromArgb(185, 28, 28) : Color.FromArgb(252, 165, 165);
                        deltaFg = dark ? Color.FromArgb(252, 165, 165) : Color.FromArgb(220, 38, 38);
                        boldDelta = true;
                    }
                }
                bool isCur = (dgvMeasure.Rows.Count == activePatchIdx);
                string stripLbl = (isCur ? "▶ " : "") + p.ToString() + "%";
                int r = dgvMeasure.Rows.Add(stripLbl, tLbl, vStr, dStr);
                Color curBg = dark ? Color.FromArgb(22, 78, 99) : Color.FromArgb(207, 250, 254);
                Color curFg = dark ? Color.FromArgb(165, 243, 252) : Color.FromArgb(14, 116, 144);
                if (isCur)
                {
                    dgvMeasure.Rows[r].Cells[0].Style.BackColor = curBg;
                    dgvMeasure.Rows[r].Cells[0].Style.ForeColor = curFg;
                    dgvMeasure.Rows[r].Cells[0].Style.SelectionBackColor = curBg;
                    dgvMeasure.Rows[r].Cells[0].Style.SelectionForeColor = curFg;
                    dgvMeasure.Rows[r].Cells[0].Style.Font = new Font(dgvMeasure.Font, FontStyle.Bold);
                    dgvMeasure.Rows[r].Cells[1].Style.BackColor = curBg;
                    dgvMeasure.Rows[r].Cells[1].Style.SelectionBackColor = curBg;
                    dgvMeasure.Rows[r].Cells[3].Style.BackColor = curBg;
                    dgvMeasure.Rows[r].Cells[3].Style.SelectionBackColor = curBg;
                    if (!map.ContainsKey(p.ToString()))
                    {
                        cellBg = curBg;
                        cellSelBg = curBg;
                    }
                }
                dgvMeasure.Rows[r].Cells[2].Style.BackColor = cellBg;
                dgvMeasure.Rows[r].Cells[2].Style.ForeColor = cellFg;
                dgvMeasure.Rows[r].Cells[2].Style.SelectionBackColor = cellSelBg;
                dgvMeasure.Rows[r].Cells[2].Style.SelectionForeColor = cellFg;
                dgvMeasure.Rows[r].Cells[3].Style.ForeColor = deltaFg;
                if (boldDelta)
                {
                    dgvMeasure.Rows[r].Cells[2].Style.Font = new Font(dgvMeasure.Font, FontStyle.Bold);
                    dgvMeasure.Rows[r].Cells[3].Style.Font = new Font(dgvMeasure.Font, FontStyle.Bold);
                }
            }
            if (activePatchIdx < 0) activePatchIdx = 0;
            if (activePatchIdx >= Consts.PATCHES.Length) activePatchIdx = Consts.PATCHES.Length - 1;
            if (dgvMeasure.Rows.Count > activePatchIdx)
            {
                try
                {
                    dgvMeasure.CurrentCell = dgvMeasure.Rows[activePatchIdx].Cells[2];
                    if (activePatchIdx < dgvMeasure.FirstDisplayedScrollingRowIndex || activePatchIdx >= dgvMeasure.FirstDisplayedScrollingRowIndex + Math.Max(1, dgvMeasure.DisplayedRowCount(false)))
                    {
                        dgvMeasure.FirstDisplayedScrollingRowIndex = Math.Max(0, activePatchIdx - 2);
                    }
                }
                catch { }
            }
            lblKpiMeasure.Text = string.Format("PASS: {0}  •  WARN: {1}  •  FAIL: {2}  |  Scan: {3}%", passC, warnC, failC, Consts.PATCHES[activePatchIdx]);
            suppressGridEvents = false;
            RenderMeasureChart();
        }

        private void UpdateActiveRowHighlight()
        {
            bool dark = IsDark;
            Color surface = dark ? Color.FromArgb(30, 41, 59) : Color.White;
            Color fg = dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
            Color curBg = dark ? Color.FromArgb(22, 78, 99) : Color.FromArgb(207, 250, 254);
            Color curFg = dark ? Color.FromArgb(165, 243, 252) : Color.FromArgb(14, 116, 144);
            var map = job.variants[activeVar].values[activeCh];

            suppressGridEvents = true;
            for (int r = 0; r < dgvMeasure.Rows.Count && r < Consts.PATCHES.Length; r++)
            {
                int p = Consts.PATCHES[r];
                bool isCur = (r == activePatchIdx);
                dgvMeasure.Rows[r].Cells[0].Value = (isCur ? "▶ " : "") + p.ToString() + "%";
                dgvMeasure.Rows[r].Cells[0].Style.BackColor = isCur ? curBg : surface;
                dgvMeasure.Rows[r].Cells[0].Style.ForeColor = isCur ? curFg : fg;
                dgvMeasure.Rows[r].Cells[0].Style.SelectionBackColor = isCur ? curBg : surface;
                dgvMeasure.Rows[r].Cells[0].Style.SelectionForeColor = isCur ? curFg : fg;
                dgvMeasure.Rows[r].Cells[0].Style.Font = new Font(dgvMeasure.Font, isCur ? FontStyle.Bold : FontStyle.Regular);
                dgvMeasure.Rows[r].Cells[1].Style.BackColor = isCur ? curBg : surface;
                dgvMeasure.Rows[r].Cells[1].Style.SelectionBackColor = isCur ? curBg : surface;
                dgvMeasure.Rows[r].Cells[3].Style.BackColor = isCur ? curBg : surface;
                dgvMeasure.Rows[r].Cells[3].Style.SelectionBackColor = isCur ? curBg : surface;
                if (!map.ContainsKey(p.ToString()))
                {
                    dgvMeasure.Rows[r].Cells[2].Style.BackColor = isCur ? curBg : surface;
                    dgvMeasure.Rows[r].Cells[2].Style.SelectionBackColor = isCur ? curBg : surface;
                }
            }
            suppressGridEvents = false;
            string curTxt = lblKpiMeasure.Text;
            int barIdx = curTxt.IndexOf('|');
            string prefix = (barIdx >= 0) ? curTxt.Substring(0, barIdx).Trim() : curTxt.Trim();
            lblKpiMeasure.Text = prefix + "  |  Scan: " + Consts.PATCHES[activePatchIdx] + "%";
        }

        private void DgvMeasure_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (suppressGridEvents || e.ColumnIndex != 2 || e.RowIndex < 0 || e.RowIndex >= Consts.PATCHES.Length) return;
            int editedIdx = e.RowIndex;
            int p = Consts.PATCHES[editedIdx];
            var map = job.variants[activeVar].values[activeCh];
            object raw = dgvMeasure.Rows[editedIdx].Cells[2].Value;
            string s = raw == null ? "" : raw.ToString().Trim();
            if (s.Length == 0)
            {
                map.Remove(p.ToString());
            }
            else
            {
                double val;
                if (double.TryParse(s.Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out val) && val >= 0 && val <= 100)
                {
                    double rounded = Math.Round(val, 2);
                    map[p.ToString()] = rounded;
                    PlayScanBeep(activeCh, p, rounded, map.Count);
                }
            }
            MarkDirty();
            activePatchIdx = Math.Min(editedIdx + 1, Consts.PATCHES.Length - 1);
            // Defer RefreshMeasure until WinForms finishes committing the cell edit (fixes re-entrant SetCurrentCellAddressCore error!)
            this.BeginInvoke(new Action(delegate
            {
                RefreshMeasure();
            }));
        }

        private void RenderMeasureChart()
        {
            var prof = job.GetActiveProfile();
            var v = job.variants[activeVar];
            bool dev = chkSingleDev.Checked;
            bool dark = IsDark;
            var list = new List<ChartSeries>();
            if (chkSingleTarget.Checked)
            {
                var tv = new double?[Consts.PATCHES.Length];
                for (int i = 0; i < Consts.PATCHES.Length; i++)
                    tv[i] = dev ? 0.0 : prof.GetTarget(activeCh, Consts.PATCHES[i]);
                list.Add(new ChartSeries { Label = "Target", Color = dark ? Color.FromArgb(148, 163, 184) : Color.Gray, Dashed = true, Values = tv });
            }
            string[] chs = chkSingleAllCmyk.Checked ? Consts.CHANNELS : new string[] { activeCh };
            foreach (string ch in chs)
            {
                var mv = new double?[Consts.PATCHES.Length];
                for (int i = 0; i < Consts.PATCHES.Length; i++)
                {
                    int p = Consts.PATCHES[i];
                    double val;
                    if (v.values[ch].TryGetValue(p.ToString(), out val))
                        mv[i] = dev ? (val - prof.GetTarget(ch, p)) : val;
                }
                list.Add(new ChartSeries { Label = v.name + " " + ch, Color = Consts.ChannelColor(ch, dark), Dashed = false, Values = mv });
            }
            chartMeasure.Title = T("Grafik ", "Chart ") + v.name + (chkSingleAllCmyk.Checked ? " (CMYK)" : " (" + activeCh + ")");
            chartMeasure.DevMode = dev;
            chartMeasure.DarkMode = dark;
            chartMeasure.Series = list;
            chartMeasure.Invalidate();
        }

        private void RefreshCompare()
        {
            var prof = job.GetActiveProfile();
            bool dark = IsDark;
            Color[] pal = dark ? Consts.PALETTE_DARK : Consts.PALETTE_LIGHT;

            dgvCompare.Columns.Clear();
            dgvCompare.Columns.Add("s", "Strip");
            dgvCompare.Columns.Add("t", "Target");
            foreach (VariantData v in job.variants) dgvCompare.Columns.Add(v.id, v.name);
            dgvCompare.Rows.Clear();
            foreach (int p in Consts.PATCHES)
            {
                var row = new object[2 + job.variants.Count];
                row[0] = p.ToString() + "%";
                row[1] = prof.GetTarget(cmpCh, p).ToString("0.00", CultureInfo.InvariantCulture) + "%";
                for (int i = 0; i < job.variants.Count; i++)
                {
                    double val;
                    row[2 + i] = job.variants[i].values[cmpCh].TryGetValue(p.ToString(), out val) ? val.ToString("0.00", CultureInfo.InvariantCulture) + "%" : "—";
                }
                dgvCompare.Rows.Add(row);
            }

            flpCmpToggles.Controls.Clear();
            var list = new List<ChartSeries>();
            bool dev = chkCmpDev.Checked;
            if (chkCmpTarget.Checked)
            {
                var tv = new double?[Consts.PATCHES.Length];
                for (int i = 0; i < Consts.PATCHES.Length; i++) tv[i] = dev ? 0.0 : prof.GetTarget(cmpCh, Consts.PATCHES[i]);
                list.Add(new ChartSeries { Label = "Target", Color = dark ? Color.FromArgb(148, 163, 184) : Color.Gray, Dashed = true, Values = tv });
            }
            for (int i = 0; i < job.variants.Count; i++)
            {
                VariantData vd = job.variants[i];
                var chk = new CheckBox { Text = vd.name, Checked = vd.visible, AutoSize = true, ForeColor = dark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42) };
                chk.CheckedChanged += delegate { vd.visible = chk.Checked; RefreshCompare(); };
                flpCmpToggles.Controls.Add(chk);
                if (!vd.visible) continue;
                var mv = new double?[Consts.PATCHES.Length];
                for (int j = 0; j < Consts.PATCHES.Length; j++)
                {
                    int p = Consts.PATCHES[j];
                    double val;
                    if (vd.values[cmpCh].TryGetValue(p.ToString(), out val))
                        mv[j] = dev ? (val - prof.GetTarget(cmpCh, p)) : val;
                }
                list.Add(new ChartSeries { Label = vd.name, Color = pal[i % pal.Length], Dashed = false, Values = mv });
            }
            chartCompare.Title = T("Perbandingan Kurva Channel ", "Curve Comparison Channel ") + cmpCh;
            chartCompare.DevMode = dev;
            chartCompare.DarkMode = dark;
            chartCompare.Series = list;
            chartCompare.Invalidate();
        }

        private void RefreshProfiles()
        {
            job.EnsureValid();
            if (editProfIdx >= job.profiles.Count) editProfIdx = 0;
            suppressGridEvents = true;
            lstProfiles.Items.Clear();
            foreach (ProfileData p in job.profiles) lstProfiles.Items.Add(p.name);
            lstProfiles.SelectedIndex = editProfIdx;
            var ep = job.profiles[editProfIdx];
            txtProfName.Text = ep.name;
            numPassTol.Value = Math.Max(numPassTol.Minimum, Math.Min(numPassTol.Maximum, (decimal)ep.passTol));
            numWarnTol.Value = Math.Max(numWarnTol.Minimum, Math.Min(numWarnTol.Maximum, (decimal)ep.warnTol));
            dgvProfTargets.Rows.Clear();
            foreach (int p in Consts.PROFILE_STEPS)
            {
                double val;
                ep.targets[profCh].TryGetValue(p.ToString(), out val);
                dgvProfTargets.Rows.Add(profCh + " • Strip " + p + "%", val.ToString("0.00", CultureInfo.InvariantCulture));
            }
            suppressGridEvents = false;
        }

        private void RefreshSummary()
        {
            bool isYear = rbYear.Checked;
            bool isMonth = rbMonth.Checked;
            bool isRange = rbRange.Checked;
            numSumYear.Visible = !isRange;
            cmbSumMonth.Visible = isMonth;
            dtpSumStart.Visible = isRange;
            dtpSumEnd.Visible = isRange;

            int y = (int)numSumYear.Value;
            int m = Math.Max(1, cmbSumMonth.SelectedIndex + 1);
            string ds = dtpSumStart.Value.ToString("yyyy-MM-dd");
            string de = dtpSumEnd.Value.ToString("yyyy-MM-dd");
            if (string.CompareOrdinal(ds, de) > 0) { string tmp = ds; ds = de; de = tmp; }

            var filtered = summaryJobs.Where(it =>
            {
                string jd = it.Job.jobDate ?? "";
                if (isYear) return jd.StartsWith(y.ToString("0000") + "-");
                if (isMonth) return jd.StartsWith(y.ToString("0000") + "-" + m.ToString("00") + "-");
                return string.CompareOrdinal(jd, ds) >= 0 && string.CompareOrdinal(jd, de) <= 0;
            }).ToList();

            int totPts = 0, totPass = 0, totWarn = 0, totFail = 0;
            double sumAbs = 0, maxAbs = 0;
            dgvSummary.Rows.Clear();
            foreach (SummaryItem it in filtered)
            {
                int t, p, w, f; double avg, mx;
                it.Job.ComputeStats(sumCh, out t, out p, out w, out f, out avg, out mx);
                totPts += t; totPass += p; totWarn += w; totFail += f;
                sumAbs += avg * t;
                if (mx > maxAbs) maxAbs = mx;
                string pp = t > 0 ? ((double)p / t * 100.0).ToString("0.0") + "%" : "—";
                dgvSummary.Rows.Add(it.Job.jobDate, string.IsNullOrEmpty(it.Job.jobName) ? it.FileName : it.Job.jobName, it.Job.designCode, it.Job.operatorName, t, pp, t > 0 ? avg.ToString("0.00") + "%" : "—");
            }
            lblSumKpi.Text = string.Format(
                T("File/Job: {0}  |  Titik: {1}  |  PASS: {2} (P:{3} W:{4} F:{5})  |  Avg |Δ|: {6}",
                  "Files/Jobs: {0}  |  Points: {1}  |  PASS: {2} (P:{3} W:{4} F:{5})  |  Avg |Δ|: {6}"),
                filtered.Count, totPts, totPts > 0 ? ((double)totPass / totPts * 100.0).ToString("0.0") + "%" : "—",
                totPass, totWarn, totFail, totPts > 0 ? (sumAbs / totPts).ToString("0.00") + "%" : "—");

            string[] months = IsEn ? Consts.MONTHS_SHORT_EN : Consts.MONTHS_SHORT_ID;
            if (isYear)
            {
                var vals = new double?[12];
                for (int mm = 1; mm <= 12; mm++)
                {
                    string pref = y.ToString("0000") + "-" + mm.ToString("00") + "-";
                    int t = 0, p = 0;
                    foreach (SummaryItem it in filtered)
                    {
                        if ((it.Job.jobDate ?? "").StartsWith(pref))
                        {
                            int jt, jp, jw, jf; double ja, jm;
                            it.Job.ComputeStats(sumCh, out jt, out jp, out jw, out jf, out ja, out jm);
                            t += jt; p += jp;
                        }
                    }
                    if (t > 0) vals[mm - 1] = (double)p / t * 100.0;
                }
                chartSummary.Title = T("Tren Bulanan % PASS — Tahun ", "Monthly % PASS Trend — ") + y;
                chartSummary.Labels = months;
                chartSummary.Values = vals;
            }
            else
            {
                var lbs = new string[filtered.Count];
                var vals = new double?[filtered.Count];
                for (int i = 0; i < filtered.Count; i++)
                {
                    lbs[i] = string.IsNullOrEmpty(filtered[i].Job.jobName) ? filtered[i].Job.jobDate : filtered[i].Job.jobName;
                    if (lbs[i].Length > 10) lbs[i] = lbs[i].Substring(0, 10);
                    int jt, jp, jw, jf; double ja, jm;
                    filtered[i].Job.ComputeStats(sumCh, out jt, out jp, out jw, out jf, out ja, out jm);
                    if (jt > 0) vals[i] = (double)jp / jt * 100.0;
                }
                chartSummary.Title = isMonth
                    ? (T("Rekap % PASS — ", "Summary % PASS — ") + months[m - 1] + " " + y)
                    : (T("Rekap % PASS — ", "Summary % PASS — ") + ds + " – " + de);
                chartSummary.Labels = lbs;
                chartSummary.Values = vals;
            }
            chartSummary.DarkMode = IsDark;
            chartSummary.Invalidate();
        }

        private void SimulateOnePoint()
        {
            var prof = job.GetActiveProfile();
            var map = job.variants[activeVar].values[activeCh];
            if (activePatchIdx < 0 || activePatchIdx >= Consts.PATCHES.Length) activePatchIdx = 0;
            int targetPatch = Consts.PATCHES[activePatchIdx];
            double tgt = prof.GetTarget(activeCh, targetPatch);
            var rnd = new Random();
            double val = Math.Max(0, Math.Min(100, tgt + (rnd.NextDouble() - 0.45) * 4.8));
            double rval = Math.Round(val, 2);
            map[targetPatch.ToString()] = rval;
            PlayScanBeep(activeCh, targetPatch, rval, map.Count);
            MarkDirty();
            activePatchIdx = Math.Min(activePatchIdx + 1, Consts.PATCHES.Length - 1);
            SetStatus(T("Simulasi: ", "Simulated: ") + activeCh + " " + targetPatch + "% = " + val.ToString("0.00", CultureInfo.InvariantCulture) + "%");
            RefreshMeasure();
        }

        private void ParsePasteLog()
        {
            var map = job.variants[activeVar].values[activeCh];
            int idx = Math.Max(0, Math.Min(activePatchIdx, Consts.PATCHES.Length - 1));
            foreach (string line in txtPaste.Lines)
            {
                double? dv = Consts.ParseDot(line);
                if (!dv.HasValue) continue;
                if (idx >= Consts.PATCHES.Length) break;
                map[Consts.PATCHES[idx].ToString()] = dv.Value;
                idx++;
            }
            activePatchIdx = Math.Min(idx, Consts.PATCHES.Length - 1);
            MarkDirty();
            txtPaste.Clear();
            RefreshMeasure();
            SetStatus(T("Paste Log selesai dimasukkan.", "Paste log inserted."));
        }

        private void RenameActiveVariant()
        {
            var v = job.variants[activeVar];
            var dlg = new Form
            {
                Text = T("Ganti Nama Tembakan", "Rename Reading"),
                Size = new Size(320, 125),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = IsDark ? Color.FromArgb(30, 41, 59) : SystemColors.Control,
                ForeColor = IsDark ? Color.White : Color.Black
            };
            var tb = new TextBox { Text = v.name, Location = new Point(12, 14), Width = 280 };
            var ok = new Button { Text = T("Simpan", "Save"), DialogResult = DialogResult.OK, Location = new Point(136, 48), Width = 75 };
            var cn = new Button { Text = T("Batal", "Cancel"), DialogResult = DialogResult.Cancel, Location = new Point(217, 48), Width = 75 };
            dlg.Controls.AddRange(new Control[] { tb, ok, cn });
            dlg.AcceptButton = ok;
            if (dlg.ShowDialog(this) == DialogResult.OK && tb.Text.Trim().Length > 0)
            {
                v.name = tb.Text.Trim();
                RefreshMeasure();
            }
        }

        private string AppDataFile(string name)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "iCPlate2XTQC");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, name);
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "icplate2xtqc_" + name);
            }
        }

        private void LoadGlobalProfiles()
        {
            try
            {
                string p = AppDataFile("profiles.json");
                if (File.Exists(p))
                {
                    var list = serializer.Deserialize<List<ProfileData>>(File.ReadAllText(p));
                    if (list != null && list.Count > 0)
                    {
                        job.profiles = list;
                        job.activeProfileId = list[0].id;
                        job.EnsureValid();
                    }
                }
            }
            catch { }
        }

        private void SaveGlobalProfiles()
        {
            try
            {
                job.EnsureValid();
                File.WriteAllText(AppDataFile("profiles.json"), serializer.Serialize(job.profiles));
            }
            catch { }
        }

        private void MergeGlobalProfilesIntoJob(JobData targetJob)
        {
            try
            {
                string p = AppDataFile("profiles.json");
                if (File.Exists(p))
                {
                    var globalList = serializer.Deserialize<List<ProfileData>>(File.ReadAllText(p));
                    if (globalList != null && globalList.Count > 0)
                    {
                        var merged = new List<ProfileData>(globalList);
                        if (targetJob.profiles != null)
                        {
                            foreach (ProfileData jp in targetJob.profiles)
                            {
                                bool exists = false;
                                foreach (ProfileData gp in merged)
                                {
                                    if (gp.id == jp.id || string.Equals(gp.name, jp.name, StringComparison.OrdinalIgnoreCase))
                                    {
                                        exists = true;
                                        break;
                                    }
                                }
                                if (!exists) merged.Add(jp);
                            }
                        }
                        targetJob.profiles = merged;
                        targetJob.EnsureValid();
                        File.WriteAllText(p, serializer.Serialize(merged));
                    }
                }
            }
            catch { }
        }

        private void MarkDirty()
        {
            isDirty = true;
            try
            {
                File.WriteAllText(AppDataFile("autosave.json"), serializer.Serialize(job));
            }
            catch { }
        }

        private void ClearAutosave()
        {
            try
            {
                string p = AppDataFile("autosave.json");
                if (File.Exists(p)) File.Delete(p);
            }
            catch { }
        }

        private void TryRestoreAutosave()
        {
            try
            {
                string p = AppDataFile("autosave.json");
                if (!File.Exists(p)) return;
                var loaded = serializer.Deserialize<JobData>(File.ReadAllText(p));
                if (loaded == null) return;
                loaded.EnsureValid();
                int cnt = 0;
                foreach (VariantData v in loaded.variants)
                    foreach (string ch in Consts.CHANNELS)
                        cnt += v.values[ch].Count;
                bool hasMeta = !string.IsNullOrEmpty(loaded.jobName) || !string.IsNullOrEmpty(loaded.designCode);
                if (cnt == 0 && !hasMeta) return;
                string msg = IsEn
                    ? "Unsaved session found (" + cnt + " points). Restore it?"
                    : "Ditemukan sesi terakhir yang belum disimpan (" + cnt + " titik). Pulihkan sesi tersebut?";
                if (MessageBox.Show(msg, T("Pulihkan Sesi", "Restore Session"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    MergeGlobalProfilesIntoJob(loaded);
                    job = loaded;
                    activeVar = 0;
                    editProfIdx = 0;
                    isDirty = true;
                    RefreshAll();
                    SetStatus(T("Sesi terakhir dipulihkan (" + cnt + " titik).", "Last session restored (" + cnt + " points)."));
                }
                else
                {
                    ClearAutosave();
                }
            }
            catch { }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (isDirty)
            {
                DialogResult dr = MessageBox.Show(
                    T("Ada perubahan yang belum di-Save As Job. Simpan dulu sebelum keluar?",
                      "There are unsaved changes. Save As Job before exiting?"),
                    T("Belum Disimpan", "Unsaved Changes"),
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning);
                if (dr == DialogResult.Cancel)
                {
                    e.Cancel = true;
                    return;
                }
                if (dr == DialogResult.Yes)
                {
                    if (!SaveJobFile())
                    {
                        e.Cancel = true;
                        return;
                    }
                }
                else
                {
                    ClearAutosave();
                }
            }
            DisconnectSerial();
        }

        private void PlayScanBeep(string ch, int patch, double measured, int filledCount)
        {
            if (!settings.soundEnabled) return;
            var prof = job.GetActiveProfile();
            double dev = Math.Abs(measured - prof.GetTarget(ch, patch));
            bool isFail = dev > prof.warnTol;
            bool isWarn = !isFail && dev > prof.passTol;
            bool isComplete = filledCount >= Consts.PATCHES.Length;

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (isComplete)
                    {
                        Console.Beep(880, 90);
                        Console.Beep(1180, 180);
                    }
                    else if (isFail)
                    {
                        Console.Beep(380, 120);
                        System.Threading.Thread.Sleep(60);
                        Console.Beep(380, 160);
                    }
                    else if (isWarn)
                    {
                        Console.Beep(650, 140);
                    }
                    else
                    {
                        Console.Beep(950, 80);
                    }
                }
                catch { }
            });
        }

        private bool SaveJobFile()
        {
            string dir = Consts.DefaultExportDir(job.jobDate);
            string fname = Consts.SuggestFileName(job.jobName, job.designCode, "icpjob.json");
            using (var sfd = new SaveFileDialog { InitialDirectory = dir, FileName = fname, Filter = "iCPlate2 XT Job (*.icpjob.json;*.json)|*.json" })
            {
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, serializer.Serialize(job));
                    isDirty = false;
                    ClearAutosave();
                    SetStatus(T("Tersimpan: ", "Saved: ") + sfd.FileName);
                    return true;
                }
            }
            return false;
        }

        private void OpenJobFile()
        {
            using (var ofd = new OpenFileDialog { Filter = "iCPlate2 XT Job (*.json)|*.json" })
            {
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        var loaded = serializer.Deserialize<JobData>(File.ReadAllText(ofd.FileName));
                        if (loaded != null)
                        {
                            loaded.EnsureValid();
                            MergeGlobalProfilesIntoJob(loaded);
                            job = loaded;
                            activeVar = 0;
                            editProfIdx = 0;
                            isDirty = false;
                            ClearAutosave();
                            RefreshAll();
                            SetStatus(T("Dibuka: ", "Opened: ") + ofd.FileName);
                        }
                    }
                    catch (Exception ex) { MessageBox.Show(T("File tidak valid: ", "Invalid file: ") + ex.Message); }
                }
            }
        }

        private void ImportSummaryFiles()
        {
            using (var ofd = new OpenFileDialog { Multiselect = true, Filter = "iCPlate2 XT Job (*.json)|*.json" })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                int ok = 0;
                foreach (string fn in ofd.FileNames)
                {
                    try
                    {
                        var loaded = serializer.Deserialize<JobData>(File.ReadAllText(fn));
                        if (loaded != null)
                        {
                            loaded.EnsureValid();
                            summaryJobs.Add(new SummaryItem { FileName = Path.GetFileName(fn), Job = loaded });
                            ok++;
                        }
                    }
                    catch { }
                }
                RefreshSummary();
                SetStatus(ok + T(" file berhasil diimpor ke Summary Rekap.", " file(s) imported into Summary Report."));
            }
        }

        private void RefreshPorts()
        {
            cmbPorts.Items.Clear();
            foreach (string p in SerialPort.GetPortNames()) cmbPorts.Items.Add(p);
            if (cmbPorts.Items.Count > 0) cmbPorts.SelectedIndex = 0;
        }

        private void ConnectSerial()
        {
            if (cmbPorts.SelectedItem == null) { MessageBox.Show(T("Pilih port COM terlebih dahulu.", "Select a COM port first.")); return; }
            DisconnectSerial();
            try
            {
                int baud = int.Parse(cmbBaud.SelectedItem.ToString());
                serialBuffer = "";
                serialPort = new SerialPort(cmbPorts.SelectedItem.ToString(), baud, Parity.None, 8, StopBits.One);
                serialPort.DtrEnable = true;
                serialPort.RtsEnable = true;
                serialPort.Handshake = Handshake.None;
                serialPort.ReadTimeout = 500;
                serialPort.DataReceived += SerialPort_DataReceived;
                serialPort.Open();
                btnConnect.Enabled = false;
                btnDisconnect.Enabled = true;
                UpdateConnStatusLabel();
                SetStatus(T("Terhubung ke ", "Connected to ") + serialPort.PortName + " @ " + baud);
            }
            catch (Exception ex) { MessageBox.Show(T("Gagal membuka port: ", "Failed to open port: ") + ex.Message); }
        }

        private void DisconnectSerial()
        {
            try
            {
                if (serialPort != null)
                {
                    if (serialPort.IsOpen) serialPort.Close();
                    serialPort.Dispose();
                    serialPort = null;
                }
            }
            catch { }
            if (btnConnect != null) btnConnect.Enabled = true;
            if (btnDisconnect != null) btnDisconnect.Enabled = false;
            UpdateConnStatusLabel();
        }

        private void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                string chunk = serialPort.ReadExisting();
                if (string.IsNullOrEmpty(chunk)) return;
                this.BeginInvoke(new Action(delegate
                {
                    string safe = chunk.Replace("\r", "\\r").Replace("\n", "\\n");
                    txtSerialLog.AppendText("[RAW] " + safe + Environment.NewLine);
                    serialBuffer += chunk.Replace("\r\n", "\n").Replace("\r", "\n");
                    int nlIdx;
                    while ((nlIdx = serialBuffer.IndexOf('\n')) >= 0)
                    {
                        string line = serialBuffer.Substring(0, nlIdx).Trim();
                        serialBuffer = serialBuffer.Substring(nlIdx + 1);
                        if (line.Length == 0) continue;
                        double? dv = Consts.ParseDot(line);
                        if (dv.HasValue)
                        {
                            var map = job.variants[activeVar].values[activeCh];
                            if (activePatchIdx < 0 || activePatchIdx >= Consts.PATCHES.Length) activePatchIdx = 0;
                            int p = Consts.PATCHES[activePatchIdx];
                            map[p.ToString()] = dv.Value;
                            PlayScanBeep(activeCh, p, dv.Value, map.Count);
                            MarkDirty();
                            activePatchIdx = Math.Min(activePatchIdx + 1, Consts.PATCHES.Length - 1);
                            SetStatus(T("Serial masuk: ", "Serial received: ") + activeCh + " " + p + "% = " + dv.Value.ToString("0.00", CultureInfo.InvariantCulture) + "%");
                            RefreshMeasure();
                        }
                    }
                }));
            }
            catch { }
        }

        private void SetStatus(string msg)
        {
            if (lblStatusBar != null) lblStatusBar.Text = msg;
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
