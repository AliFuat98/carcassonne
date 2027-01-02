using System.Text;
using UnityEngine;

namespace Yol
{
    /// The notice board of a place: prices in chalk, and slips of paper with jobs. It is the only place where they stand.
    public class Board : MonoBehaviour
    {
        /// Farther away nobody can read it, so the letters are not drawn.
        const float Readable = 16, Interval = .4f;

        public int Place;
        public Font Font;
        public Material Letters;
        /// Columns: goods, to buy, to sell, the place that is said to pay most.
        public TextMesh Goods, Buy, Sell, Heard;
        /// One per notice: the paper and what is on it.
        public GameObject[] Papers;
        public TextMesh[] Slips;
        public Color Up, Down;

        static Material letters;
        /// For everything else in the game that is written on.
        public static Material Ink => letters;
        public static Material InkFor(Material letters, Font font) => Board.letters ? Board.letters : Board.letters = new Material(letters) { mainTexture = font.material.mainTexture };
        Renderer[] texts;
        float next;

        void Awake()
        {
            // The picture of the letters is made while playing, so the material can only get it here.
            InkFor(Letters, Font);
            texts = new Renderer[4 + Slips.Length];
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i] = (i switch { 0 => Goods, 1 => Buy, 2 => Sell, 3 => Heard, _ => Slips[i - 4] }).GetComponent<Renderer>();
                texts[i].sharedMaterial = letters;
                texts[i].enabled = false;
            }
        }

        void Update()
        {
            if (Time.time < next) return;
            next = Time.time + Interval;
            var cam = Camera.main;
            bool on = cam && Place >= 0 && Trade.Instance && Trade.Instance.IsSpawned && (cam.transform.position - transform.position).sqrMagnitude < Readable * Readable;
            foreach (var t in texts)
                if (t.enabled != on) t.enabled = on;
            var freight = Freight.Instance;
            for (int i = 0; i < Papers.Length; i++)
            {
                var job = Place >= 0 && freight && freight.IsSpawned ? freight.At(Place * Freight.PerPlace + i) : default;
                if (Papers[i].activeSelf != (job.Id != 0)) Papers[i].SetActive(job.Id != 0);
                if (on) Set(Slips[i], Notice(job));
            }
            if (on) Prices();
        }

        static string Notice(Job job)
        {
            if (job.Id == 0) return "";
            string goods = $"{job.Count} {ItemInfo.Of(job.Kind).Short}\n{Places.All[job.To].To}\n";
            return goods + (job.Taken ? $"ALINDI {job.Arrived}/{job.Count}" : $"{job.Count * job.Fee} lira");
        }

        void Prices()
        {
            var trade = Trade.Instance;
            StringBuilder goods = new("\n"), buy = new("AL\n"), sell = new("SAT\n"), heard = new("EN İYİ YER\n");
            bool sure = Player.Local && Player.Local.Skills.Has(Skill.SharpEars); // every player sees their own board
            string up = ColorUtility.ToHtmlStringRGB(Up), down = ColorUtility.ToHtmlStringRGB(Down);
            for (int k = 0; k < Trade.Kinds; k++)
            {
                var kind = Trade.Good(k);
                var q = trade.QuoteOf(Place, kind);
                bool here = Trade.Sells(Place, kind);
                string Moved(string s) => q.Trend == 0 ? s : $"<color=#{(q.Trend > 0 ? up : down)}>{(q.Trend > 0 ? "▲" : "▼")} {s}</color>";
                goods.Append(ItemInfo.Of(kind).Short).Append('\n');
                buy.Append(here ? Moved(q.Price.ToString()) : "-").Append('\n');
                sell.Append(here ? trade.SellPrice(Place, kind).ToString() : Moved(q.Price.ToString())).Append('\n');
                var (place, price) = trade.Best(Place, kind, sure);
                heard.Append(place == Place ? "-\n" : $"{Places.All[place].Short} {(sure ? "" : "~")}{price}\n");
            }
            if (trade.Debt > 0) goods.Append($"<color=#{down}>Veresiye borcu: {trade.Debt} lira</color>");
            Set(Goods, goods.ToString());
            Set(Buy, buy.ToString());
            Set(Sell, sell.ToString());
            Set(Heard, heard.ToString());
        }

        static void Set(TextMesh mesh, string text)
        {
            if (mesh.text != text) mesh.text = text;
        }
    }
}
