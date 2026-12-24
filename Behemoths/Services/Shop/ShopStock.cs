using System;
using System.Collections.Generic;

namespace Behemoths.Services.Shop
{
    /// <summary>What a boss can spend money on. The numbers go in the save, so only ever add to the end.</summary>
    internal enum Item
    {
        Special = 0,
        Range = 1,
        Sight = 2,
        Hearing = 3,
        Speed = 4,
        Stun = 5,
        Rest = 6,
        Overtime = 7,
        /// <summary>The Pony takes the Huntsman along.</summary>
        Rider = 8,
    }

    /// <summary>One monster as a customer: what it is called and what the store will sell it.</summary>
    internal sealed class Kind
    {
        /// <summary>The brain class without its "Enemy", which is also the save key.</summary>
        public readonly string Id;
        public readonly string Name;
        /// <summary>First level its own ability is for sale. Every step after that waits a bit longer.</summary>
        public readonly int FromLevel;
        /// <summary>How the ability reads once it has this many steps. The last one is the limit.</summary>
        public readonly string[] Steps;
        private readonly Item[] shelf;

        public Kind(string id, string name, int fromLevel, Item[] shelf, params string[] steps)
        {
            Id = id;
            Name = name;
            FromLevel = fromLevel;
            this.shelf = shelf;
            Steps = steps;
        }

        public IEnumerable<Item> Shelf
        {
            get
            {
                if (Steps.Length > 0) yield return Item.Special;
                foreach (Item item in shelf) yield return item;
            }
        }

        public int Limit(Item item) => item == Item.Special ? Steps.Length : ShopStock.Limit(item);

        /// <summary>The first level this many of the item can be owned.</summary>
        public int MinLevel(Item item, int count) =>
            item == Item.Special ? FromLevel + (count - 1) * ShopStock.LevelsBetween : item == Item.Overtime ? 12 : item == Item.Rider ? 8 : 1;
    }

    /// <summary>The boss shop's shelves. No Unity types in here so it can be tested on its own.</summary>
    internal static class ShopStock
    {
        /// <summary>Levels between one step of an ability and the next.</summary>
        public const int LevelsBetween = 2;

        private static readonly Item[] All = { Item.Sight, Item.Hearing, Item.Speed, Item.Stun };
        private static readonly Item[] AllAndRange = { Item.Range, Item.Sight, Item.Hearing, Item.Speed, Item.Stun };
        // These steer their own body, so a faster nav agent would do nothing for them.
        private static readonly Item[] NotSpeed = { Item.Sight, Item.Hearing, Item.Stun };

        /// <summary>Bought for every boss at once.</summary>
        public static readonly Kind Everyone = new("Everyone", "Everyone", 1, new[] { Item.Rest, Item.Overtime });

        /// <summary>Order is the order on the wire, so new monsters go at the end.</summary>
        public static readonly Kind[] Kinds =
        {
            Everyone,
            new("SlowWalker", "Trudge", 3, new[] { Item.Range, Item.Sight, Item.Hearing, Item.Speed },
                "can't be stunned, that tickles",
                "can't be stunned, and bought a black hole. No refunds",
                "can't be stunned, and got the black hole that stays open",
                "can't be stunned, and throws his black hole at you. No refunds"),
            new("Hunter", "Huntsman", 4, new[] { Item.Hearing, Item.Speed, Item.Stun },
                "fires again, where you were running to",
                "fires twice, and shoots peepholes. He can see you",
                "fires twice, walks over if he missed, and the peepholes got bigger",
                "fires 3 in a row, walks over if he missed, and the peepholes got bigger again",
                "fires 3 in a row, walks over if he missed, and calls those holes windows now",
                "fires 3 in a row, walks over if he missed, and you might fit through the holes now",
                "fires 3 in a row, walks over if he missed, and shoots doors. If the wall is up for it"),
            new("Runner", "Reaper", 5, All,
                "hits you, then goes for your closest friend",
                "hits your friend too, and learned to spin. Let it rip-off",
                "hits your friend too, and spins twice as long. Let it rip-off",
                "hits your friend too, and now he spins at you on purpose",
                "spins at you on purpose, and bounces off any other Reaper"),
            new("Head", "Headman", 3, All,
                "pretends to give up, then comes back",
                "pretends to give up, comes back, and waits in the dark",
                "pretends to give up, comes back twice, and waits in the dark"),
            new("Robe", "Robe", 6, All,
                "lose it once and it turns up behind you",
                "turns up behind you, then behind your friend",
                "turns up behind you, then your friend, and waits for you to turn around"),
            new("Hidden", "Hidden", 4, All,
                "redecorates. Your loot is somewhere",
                "redecorates, and carries you and your stuff to the nearest other monster",
                "redecorates, carries you off, and brings friends"),
            new("Floater", "Mentalist", 5, AllAndRange,
                "throws what it lifted at whoever got away",
                "throws 3 things at whoever got away",
                "throws 3 things, and slams you 5 times. It's mostly for the noise",
                "throws 3 things, and slams you 10 times. Everyone can hear it"),
            new("Tumbler", "Chef", 3, NotSpeed,
                "misses, bounces, tries again",
                "misses, bounces, tries again, then tries your friend"),
            new("Beamer", "Clown", 5, All,
                "+1 laser, out the back",
                "+3 lasers, that's a cross. Duck",
                "+3 lasers, and they burn small holes in the walls. Hi",
                "+5 lasers, that's the whole room, and the holes got bigger. Duck",
                "+5 lasers, bigger holes, and aimlock. Keep moving",
                "+5 lasers, aimlock, the room turns, and he cuts his own doors",
                "+5 lasers, aimlock, the room turns, and he cuts bigger doors now. You're welcome",
                "+5 lasers, aimlock, the room turns, and he's going for open plan"),
            new("Bowtie", "Bowtie", 3, All,
                "screams your stuff out of your hands",
                "screams everyone's stuff out of their hands",
                "screams everyone's stuff out of their hands, and out of the cart",
                "screams your hands empty, your cart empty, and then your cart away"),
            new("ThinMan", "Shadow Child", 6, new[] { Item.Stun },
                "holds your gaze. Get behind something",
                "holds your gaze harder. Get behind something",
                "holds the gaze of 2 of you at once. Get behind something"),
            new("CeilingEye", "Peeper", 4, new[] { Item.Sight, Item.Stun },
                "stare too long and it calls 1 monster to you",
                "calls 1 monster to you, and moves on to whoever comes to help",
                "calls 2 monsters to you, and moves on to whoever comes to help"),
            new("SlowMouth", "Spewer", 5, NotSpeed,
                "done with your face, moves on to the next one",
                "done with your face, moves on to 2 more",
                "empties your stomach before it lets go, then moves on to 2 more"),
            new("ValuableThrower", "Rugrat", 4, AllAndRange,
                "throws the most expensive thing it can find",
                "throws the most expensive thing, then turns on your friend",
                "throws the most expensive thing, and got a cart. It's your cart"),
            new("Animal", "Animal", 3, All,
                "runs around and wakes up 1 monster",
                "runs around and wakes up 2 monsters",
                "runs around, wakes up 2 monsters, and they run along"),
            new("Upscream", "Upscream", 4, All,
                "1 scream calls another Upscream",
                "1 scream calls another Upscream, and they throw you to each other",
                "1 scream calls 2 more Upscreams, and they throw you around twice"),
            new("Bang", "Bangers", 4, All,
                "they spread out around you before they blow",
                "they spread out around you and blow one at a time",
                "they spread out, blow one at a time, and half of them pick your friend"),
            new("Gnome", "Gnomes", 3, All,
                "unionized. Hit one, meet all of them",
                "unionized. Don't even pick one up",
                "unionized, and learned to steal carts. Listen for the hacking"),
            new("Duck", "Apex Predator", 5, All,
                "done with you, moves on to your friend",
                "done with you, moves on to 2 friends, whoever touched it first"),
            new("Spinny", "Gambit", 4, All,
                "you spin, 1 friend gets the same prize",
                "you spin, everyone close gets the same prize",
                "you spin, everyone close gets the same prize, then one of them spins"),
            new("Shadow", "Loom", 6, new[] { Item.Speed, Item.Stun },
                "warns you, then walks to someone else",
                "warns you, walks to someone else, and changes her mind halfway",
                "warns you, prefers whoever wandered off alone, and changes her mind halfway",
                "warns you, prefers whoever is alone, changes her mind halfway, and claps twice"),
            new("Tricycle", "Bella", 3, new[] { Item.Hearing, Item.Speed, Item.Stun },
                "rings the bell and 1 monster comes to look",
                "rings the bell and 2 monsters come to look",
                "rings the bell for 2 monsters, and gives a small one a ride"),
            new("HeartHugger", "Heart Hugger", 4, NotSpeed,
                "you like it so much you drop what you're holding",
                "you drop what you're holding, then what's in your pockets"),
            new("HeadGrabber", "Headgrab", 6, All,
                "takes a head and runs for it",
                "takes a head and hides behind another monster"),
            new("Oogly", "Oogly", 6, NotSpeed,
                "drops you on the nearest Semibot",
                "drops you on the nearest Semibot, then grabs them"),
            new("BirthdayBoy", "Birthday Boy", 5, All,
                "his balloons are loaded. Pop one and you fly",
                "pop a balloon and everything close to it flies",
                "pop a balloon, everything close flies, and you land with empty hands"),
            new("BombThrower", "Cleanup Crew", 5, All,
                "the head plays dead. Don't go near it",
                "the head plays dead, preferably in your cart",
                "the head plays dead in your cart, and again if you run"),
            new("Tick", "Tick", 3, All,
                "shares its drink with 1 hurt monster",
                "shares its drink with 1 hurt monster, then jumps on your friend"),
            new("Elsa", "Elsa", 5, All,
                "holds a grudge against your friend too",
                "holds a grudge against 2 friends too",
                "holds a grudge against 2 friends too, and plays fetch. With your loot"),
            new("Snatcher", "Pony", 7, new[] { Item.Rider, Item.Sight, Item.Hearing, Item.Stun },
                "takes your stuff and spits it at your friend",
                "spits your stuff at your friend, and you at the nearest monster"),
        };

        public static readonly Kind Pony = System.Array.Find(Kinds, k => k.Id == "Snatcher");

        // What each copy adds. Past the end of the list it either sells out or keeps adding Tail.
        private static readonly Dictionary<Item, (float[] Steps, float Tail)> Effects = new()
        {
            [Item.Range] = (new[] { 3f, 2f, 1f, 1f }, 0f),
            [Item.Sight] = (new[] { 3f, 2f, 2f, 1f, 1f }, 0.5f),
            [Item.Hearing] = (new[] { 25f, 20f, 15f, 10f, 5f }, 2f),
            [Item.Speed] = (new[] { 10f, 7f, 5f, 3f, 2f, 1f, 1f, 1f }, 0f),
            [Item.Stun] = (new[] { 20f, 15f, 10f, 5f, 5f, 5f }, 0f),
            [Item.Rest] = (new[] { 15f, 10f, 10f, 5f, 5f, 5f, 5f, 5f }, 0f),
            [Item.Overtime] = (new[] { 1f }, 0f),
            [Item.Rider] = (new[] { 1f }, 0f),
        };

        public static int Limit(Item item) =>
            Effects[item].Tail > 0f ? int.MaxValue : Effects[item].Steps.Length;

        /// <summary>
        /// What owning this many comes to: meters for range and sight, percent for the rest. The
        /// game code and the boss screen both read it here, so the screen can't say anything else.
        /// </summary>
        public static float Total(Item item, int count)
        {
            (float[] steps, float tail) = Effects[item];
            float total = 0f;
            for (int i = 0; i < count && i < steps.Length; i++) total += steps[i];
            return total + Math.Max(0, count - steps.Length) * tail;
        }

        /// <summary>Price of the next one, in thousands. Straight line up, so level 200 still shops.</summary>
        public static int Price(Item item, int owned) => item switch
        {
            Item.Special => 3 + owned,
            Item.Sight or Item.Hearing => (int)(5f * (1f + 0.35f * owned)),
            Item.Stun => (int)(6f * (1f + 0.35f * owned)),
            Item.Rest => (int)(10f * (1f + 0.35f * owned)),
            Item.Overtime => 25,
            // Cheap for what it is. The pony only shops now and then, any dearer and no run would ever see it.
            Item.Rider => 4,
            _ => (int)(8f * (1f + 0.35f * owned)),
        };
    }
}
