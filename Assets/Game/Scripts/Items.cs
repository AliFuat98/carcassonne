using UnityEngine;

namespace Yol
{
    /// Same order as KINDS in ArtSource/items.py.
    public enum ItemKind : byte { Canteen, Apple, Can, Sandwich, Paper, FirstAid, Bag, Jerrycan, Wheel, Jack, Tools, Melons, Eggs, Fridge }

    /// What each kind of item is called and what it does. Tune food and water here.
    public class ItemInfo
    {
        public string Name, Take, Use;
        /// Restored by one use.
        public float Food, Water;
        /// Uses in a new one; litres for the jerrycan, percent for a wheel.
        public int Full = 1;
        /// Needs both hands. It: the same word as an object, for "Önce ... bırak".
        public bool Big;
        public string It, Unit = "";
        /// Kilos when empty, and per litre or use in it.
        public float Weight = .3f, UnitWeight;
        public float WeightOf(float amount) => Weight + UnitWeight * amount;
        /// Half the width at the place where the hand holds it, and the height of that place.
        public float Grip = .05f, GripHeight = .06f;

        // --- goods to trade; their Amount is how whole they are, 0..1 ---

        /// What a perfect one brings, lira. Above 0 makes it goods.
        public int Price;
        public bool Goods => Price > 0;
        /// Width, height and depth, metres.
        public Vector3 Size;
        /// Slides from here, and tips over from here, in m/s2 on a level bed. One person holds against Hold.
        public float Slides, Tips = 99, Hold;
        /// Hits below Safe m/s do nothing; every m/s above costs Fragile of its worth. Fall: lost when it tips over.
        public float Safe, Fragile, Fall;
        /// How far in front of the belly it is carried.
        public float Deep;
        /// Too big for the arms: carried on the back, like a porter does.
        public bool OnBack;
        /// Fits on nobody's lap in the cab.
        public bool NoLap;

        public int Worth(float whole) => Mathf.RoundToInt(Price * Mathf.Pow(whole, 1.2f));

        public bool Edible => Food > 0 || Water > 0;

        static readonly ItemInfo[] all =
        {
            new() { Name = "Matara", Take = "Matarayı al", Use = "iç", Water = 35, Full = 3, Grip = .052f, GripHeight = .12f, UnitWeight = .35f },
            new() { Name = "Elma", Take = "Elmayı al", Use = "ye", Food = 25, Water = 8, GripHeight = .045f },
            new() { Name = "Konserve", Take = "Konserveyi al", Use = "ye", Food = 60, Grip = .044f },
            new() { Name = "Sandviç", Take = "Sandviçi al", Use = "ye", Food = 45, Grip = .035f, GripHeight = .04f },
            new() { Name = "Tuvalet kâğıdı", Take = "Tuvalet kâğıdını al", Full = 3, Grip = .056f, GripHeight = .05f },
            new() { Name = "İlk yardım çantası", Take = "İlk yardım çantasını al", Weight = 1.5f, Grip = .014f, GripHeight = .20f },
            new() { Name = "Sırt çantası", Take = "Çantayı sırtına al" },
            new() { Name = "Bidon", Take = "Bidonu al", Full = 20, Big = true, It = "bidonu", Unit = " L", Grip = .20f, GripHeight = .20f, Weight = 3, UnitWeight = .75f },
            new() { Name = "Teker", Take = "Tekeri al", Full = 100, Big = true, It = "tekeri", Unit = "%", Grip = .43f, GripHeight = .56f, Weight = 24, NoLap = true },
            new() { Name = "Kriko", Take = "Krikoyu al", Grip = .05f, GripHeight = .05f, Weight = 6 },
            new() { Name = "Tamir takımı", Take = "Tamir takımını al", Full = 3, Grip = .014f, GripHeight = .15f, Weight = 9 },
            new() { Name = "Karpuz kasası", Take = "Karpuz kasasını al", It = "karpuzları", Big = true, Price = 40, Weight = 45, Grip = .30f, GripHeight = .20f, Deep = .10f,
                Size = new(.62f, .41f, .47f), Slides = 2.7f, Hold = 5, Safe = .5f, Fragile = .22f, Fall = .15f },
            new() { Name = "Yumurta kolisi", Take = "Yumurta kolisini al", It = "yumurtaları", Big = true, Price = 60, Weight = 14, Grip = .26f, GripHeight = .10f, Deep = .10f,
                Size = new(.52f, .30f, .52f), Slides = 2.2f, Hold = 7.5f, Safe = .3f, Fragile = .45f, Fall = .4f },
            new() { Name = "Buzdolabı", Take = "Buzdolabını sırtına al", It = "buzdolabını", Big = true, OnBack = true, NoLap = true, Price = 120, Weight = 70,
                Size = new(.76f, 1.65f, .73f), Slides = 3.8f, Tips = 3.6f, Hold = 3.4f, Safe = .6f, Fragile = .15f, Fall = .25f },
        };

        public static ItemInfo Of(ItemKind kind) => all[(int)kind];
    }
}
