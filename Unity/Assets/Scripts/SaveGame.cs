using System.Collections.Generic;
using System.IO;
using System.Linq;
using BianHe.Core;
using Newtonsoft.Json;
using UnityEngine;

namespace BianHe
{
    /// <summary>
    /// The saved game (save.json in the player's data folder): everything that carries from one day to the next. It is
    /// written each morning, when the morning's buying changes things, and at each closing; a game opened again starts
    /// on that morning (a closing saved goes on to the next morning). A day half played is not kept: it starts again
    /// from its morning.
    /// </summary>
    public class SaveGame
    {
        public int Version = 1;
        public string ShopName;
        public string ChefName;       // the player's own name for the chef (empty in a game saved before there was one)
        public int Day;
        public bool Settled;          // saved at the closing: the next morning is due
        public int Xp, Cash;
        public double Reputation = 1;
        public List<string> Flags = new(), Achievements = new(), OffMenu = new();
        public List<int> Tables = new();
        public int ExpansionDay = -1;
        public List<LotSave> Lots = new();
        public Dictionary<string, int> CookCounts = new(), NovelServed = new();
        public List<string> AutoDishes = new();
        public List<Waiter> Waiters = new();
        public int StaffOwed, StaffAccrued, StaffCatches, StaffNextId = 1;
        public bool StaffUnlocked;
        public List<RegularVisit> Regulars = new();
        public int Chapter1Day = -1, ImmortalDay = -1;
        public bool AutoPlate, EndingDue;
        public string PortalKind;
        public int PortalBrought;

        public class LotSave
        {
            public string Id;
            public Grade Grade;
            public int Count, HiddenBad, UnitCost;
        }

        public static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");

        /// <summary>A test run that plays the story: nothing it does is saved over the player's game.</summary>
        public static bool Disabled;

        public static bool Exists => File.Exists(FilePath);

        public static void Delete()
        {
            if (Exists) File.Delete(FilePath);
        }

        public static SaveGame Read()
        {
            try
            {
                return Exists ? JsonConvert.DeserializeObject<SaveGame>(File.ReadAllText(FilePath)) : null;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("SaveGame: can't read " + FilePath + ": " + e.Message);
                return null;
            }
        }

        public void Write()
        {
            if (Disabled) return;
            try
            {
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(this, Formatting.Indented));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("SaveGame: can't write " + FilePath + ": " + e.Message);
            }
        }

        public static SaveGame From(GameSession s) => new()
        {
            ShopName = s.ShopName, ChefName = s.ChefName, Day = s.Day.Day, Settled = s.Day.Phase == DayPhase.Settlement,
            Xp = s.Xp, Cash = s.Cash, Reputation = s.Reputation,
            Flags = s.Flags.ToList(), Achievements = s.Achievements.ToList(), OffMenu = s.OffMenu.ToList(),
            Tables = s.Premises.Bought.ToList(), ExpansionDay = s.Premises.ExpansionDay,
            Lots = s.Pantry.Lots.Select(l => new LotSave { Id = l.Id, Grade = l.Grade, Count = l.Count, HiddenBad = l.HiddenBad, UnitCost = l.UnitCost }).ToList(),
            CookCounts = s.Book.Counts.ToDictionary(kv => kv.Key, kv => kv.Value), AutoDishes = s.Book.AutoDishes.ToList(),
            NovelServed = new Dictionary<string, int>(s.NovelServed),
            Waiters = s.Staff.Waiters.ToList(), StaffOwed = s.Staff.Owed, StaffAccrued = s.Staff.Accrued, StaffCatches = s.Staff.Catches,
            StaffNextId = s.Staff.NextId, StaffUnlocked = s.Staff.Unlocked,
            Regulars = s.Regulars.ToList(), Chapter1Day = s.Chapter1Day, ImmortalDay = s.ImmortalDay,
            AutoPlate = s.AutoPlate, EndingDue = s.EndingDue,
            PortalKind = s.Day.Phase == DayPhase.BeforeOpening ? s.PortalKind : null,
            PortalBrought = s.Day.Phase == DayPhase.BeforeOpening ? s.PortalBrought : 0,
        };

        /// <summary>Puts a session back as it was saved (a closing saved: on to the next morning).</summary>
        public void Into(GameSession s)
        {
            s.ShopName = ShopName ?? "";
            s.ChefName = ChefName ?? "";
            s.Xp = Xp;
            s.Cash = Cash;
            s.Reputation = Reputation;
            s.Flags.Clear();
            foreach (var f in Flags) s.Flags.Add(f);
            s.Achievements.Clear();
            foreach (var a in Achievements) s.Achievements.Add(a);
            s.OffMenu.Clear();
            foreach (var d in OffMenu) s.OffMenu.Add(d);
            s.Premises.Restore(Tables, ExpansionDay);
            s.Pantry.Lots.Clear();
            foreach (var l in Lots.Where(l => s.Data.Ingredients.ContainsKey(l.Id) && l.Count > 0))
                s.Pantry.Lots.Add(new Lot { Id = l.Id, Grade = l.Grade, Count = l.Count, HiddenBad = l.HiddenBad, UnitCost = l.UnitCost });
            s.Book.Restore(CookCounts, AutoDishes);
            s.NovelServed.Clear();
            foreach (var kv in NovelServed) s.NovelServed[kv.Key] = kv.Value;
            s.Staff.Waiters.Clear();
            s.Staff.Waiters.AddRange(Waiters);
            foreach (var w in Waiters) w.BusyUntilMs = 0;   // (the clock starts again from nought)
            s.Staff.Owed = StaffOwed;
            s.Staff.Accrued = StaffAccrued;
            s.Staff.Catches = StaffCatches;
            s.Staff.NextId = System.Math.Max(StaffNextId, Waiters.Select(w => w.Id + 1).DefaultIfEmpty(1).Max());
            s.Staff.Unlocked = StaffUnlocked;
            s.Regulars.Clear();
            s.Regulars.AddRange(Regulars);
            s.Chapter1Day = Chapter1Day;
            s.ImmortalDay = ImmortalDay;
            s.AutoPlate = AutoPlate;
            s.EndingDue = EndingDue;
            s.Resumed(Day, Settled, PortalKind, PortalBrought);
        }
    }
}
