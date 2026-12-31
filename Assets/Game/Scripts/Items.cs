namespace Yol
{
    /// Same order as KINDS in ArtSource/items.py.
    public enum ItemKind : byte { Canteen, Apple, Can, Sandwich, Paper, FirstAid, Bag, Jerrycan, Wheel, Jack, Tools }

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
            new() { Name = "Teker", Take = "Tekeri al", Full = 100, Big = true, It = "tekeri", Unit = "%", Grip = .335f, GripHeight = .46f, Weight = 24 },
            new() { Name = "Kriko", Take = "Krikoyu al", Grip = .05f, GripHeight = .05f, Weight = 6 },
            new() { Name = "Tamir takımı", Take = "Tamir takımını al", Full = 3, Grip = .014f, GripHeight = .15f, Weight = 9 },
        };

        public static ItemInfo Of(ItemKind kind) => all[(int)kind];
    }
}
