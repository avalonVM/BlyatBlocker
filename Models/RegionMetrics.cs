using System.Windows.Media;

namespace CS2RegionPicker;

public partial class MainWindow
{
    public partial class PopItem
    {
        public bool Favorite { get; private set; }
        public bool Excluded { get; private set; }
        public string Star => Favorite ? "★" : "☆";
        public string Exclusion => Excluded ? "×" : "–";
        public int? PingMs { get; private set; }
        public int? Jitter { get; private set; }
        public int? Loss { get; private set; }
        public string PingText => PingMs is int ms ? $"{ms} ms" : Loss == null ? "…" : "—";
        public string Quality => Loss == null ? "…" : PingMs == null ? "—" :
            Loc.T(Loss > 0 || PingMs >= 140 || Jitter >= 30 ? "weak"
                : PingMs >= 70 || Jitter >= 10 ? "fair" : "good");
        public Brush PingBrush => PingMs is int ms ? (ms < 70 ? Good : ms < 140 ? Medium : Bad) : Muted;
        readonly Queue<int?> _history = new();
        public PointCollection Trend { get; private set; } = new();
        public string History => string.Join(" · ", _history.Select(p => p?.ToString() ?? "—")) + " ms";

        internal void Record(PingService.Sample sample)
        {
            PingMs = sample.Mean;
            Jitter = sample.Jitter;
            Loss = sample.Loss;
            _history.Enqueue(PingMs);
            if (_history.Count > 20) _history.Dequeue();
            double max = Math.Max(100, _history.Max() ?? 0);
            Trend = new PointCollection(_history.Select((p, i) =>
                new System.Windows.Point(i * 4, p == null ? 23 : 20 - 18 * p.Value / max)));
            Notify(string.Empty);
        }

        public void SetFlags(bool favorite, bool excluded)
        {
            Favorite = favorite;
            Excluded = excluded;
            Notify(string.Empty);
        }

        public string Continent
        {
            get
            {
                string cc = CountryCode.ToUpperInvariant();
                if (cc.Length == 2)
                    foreach (var (key, countries) in Continents)
                        if (countries.Contains(" " + cc + " ", StringComparison.Ordinal)) return key;
                if (Coord is not { } pos) return "unknown";
                var (lat, lon) = pos;
                if (lon < -130 && lat < 25 || lon >= 130 && lat < 0) return "oc";
                if (lon < -30) return lat < 8 || lat < 13 && lon > -75 ? "sa" : "na";
                if (lat > 35 && lon < 40) return "eu";
                return lat < 36 && lon < 42 ? "af" : "as";
            }
        }

        static readonly (string Key, string Countries)[] Continents =
        {
            ("eu", " AL AD AT AX BA BE BG BY CH CY CZ DE DK EE ES FI FO FR GB GG GI GR HR HU IE IM IS IT JE LI LT LU LV MC MD ME MK MT NL NO PL PT RO RS SE SI SK SM UA VA XK "),
            ("na", " AG AI AW BB BL BM BQ BS BZ CA CR CU CW DM DO GD GL GP GT HN HT JM KN KY LC MF MQ MS MX NI PA PM PR SV SX TC TT US VC VG VI "),
            ("sa", " AR BO BR CL CO EC FK GF GY PE PY SR UY VE "),
            ("oc", " AS AU CK FJ FM GU KI MH MP NC NF NR NU NZ PF PG PN PW SB TK TO TV VU WF WS "),
            ("af", " AO BF BI BJ BW CD CF CG CI CM CV DJ DZ EG EH ER ET GA GH GM GN GQ GW KE KM LR LS LY MA MG ML MR MU MW MZ NA NE NG RE RW SC SD SH SL SN SO SS ST SZ TD TG TN TZ UG YT ZA ZM ZW "),
            ("as", " AE AF AM AZ BD BH BN BT CN GE HK ID IL IN IQ IR JO JP KG KH KP KR KW KZ LA LB LK MM MN MO MV MY NP OM PH PK PS QA SA SG SY TH TJ TL TM TR TW UZ VN YE ")
        };
    }
}
