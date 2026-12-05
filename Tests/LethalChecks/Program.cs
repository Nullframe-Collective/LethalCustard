using LethalCustard;

int checks = 0;
void Check(bool condition, string name)
{
    if (!condition)
    {
        throw new Exception("FAIL " + name);
    }

    checks++;
}

(int, string)[] Crew(int count) => Enumerable.Range(1, count).Select(index => (index, "P" + index)).ToArray();

var rules = new ExpeditionRules(Quota: 50, Minutes: 1f, MaxCarry: 2, Crew: 4);
var game = new LethalGame(rules, 1);
game.Start(Crew(6), rules);
Check(game.Members.Count == 4, "the crew is capped at four");
Check(game.Phase == ExpeditionPhase.Running, "an expedition starts running");
Check(Math.Abs(game.TimeLeft - 60f) < 0.01f, "the timer starts at the rule length");

LootItem a = game.Place(LootKind.Custard, 0, 0, 0);
LootItem b = game.Place(LootKind.Trophy, 1, 0, 0);
LootItem c = game.Place(LootKind.Battery, 2, 0, 0);
Check(a.Value is >= 8 and <= 14 && b.Value is >= 45 and <= 70, "loot values stay inside their range");
Check(game.Pick(1, a.Id) == null && game.Pick(1, b.Id) == null, "a player can pick up loot");
Check(game.Pick(1, c.Id) != null, "a player cannot carry more than the limit");
Check(game.Pick(2, a.Id) != null, "carried loot cannot be taken by someone else");
Check(Math.Abs(game.Weight(1) - 13f) < 0.01f, "weight adds up");
Check(Loot.SpeedFactor(game.Weight(1)) < 1f && Loot.SpeedFactor(1000f) == ExpeditionRules.MinSpeed, "weight slows down to a floor");
Check(Loot.NoiseRadius(13f, false, false) > Loot.NoiseRadius(0f, false, false), "heavier players are louder");
Check(Loot.NoiseRadius(5f, true, false) > Loot.NoiseRadius(5f, false, false), "sprinting is louder");
Check(Loot.NoiseRadius(5f, false, true) < Loot.NoiseRadius(5f, false, false), "crouching is quieter");

LootItem dropped = game.Drop(1, 5, 0, 5);
Check(dropped == b && dropped.Carrier == LootItem.Nobody && dropped.X == 5, "dropping puts the last item down where the player stands");
Check(game.Pick(2, b.Id) == null, "dropped loot can be picked up by others");

int banked = game.Bank(1);
Check(banked == a.Value && game.Banked == a.Value && a.Banked, "banking scores the carried loot");
Check(game.Pick(3, a.Id) != null, "banked loot cannot be picked up again");

List<LootItem> lost = game.Kill(2, 9, 0, 9);
Check(lost.Count == 1 && lost[0] == b && b.X == 9 && b.Z == 9 && b.Carrier == LootItem.Nobody, "a dead player drops what they carried");
Check(!game.Member(2).Alive && game.Phase == ExpeditionPhase.Running, "one death does not end the expedition");
Check(game.Pick(2, c.Id) != null, "dead players cannot pick up loot");

game.SetAboard(1, true);
Check(!game.CanLeave, "the helicopter waits for every living player");
game.SetAboard(3, true);
game.SetAboard(4, true);
Check(game.CanLeave, "the helicopter can leave once every living player is aboard");

game.Tick(30f);
Check(game.Phase == ExpeditionPhase.Running && game.TimeLeft is > 29f and < 31f, "time runs down");
game.Tick(100f);
Check(game.Phase == ExpeditionPhase.Leaving && game.TimeLeft == 0f, "the helicopter leaves when time is up");
game.Finish();
Check(game.Phase == ExpeditionPhase.Over, "the expedition ends after leaving");
Check(game.Result == ExpeditionResult.QuotaMissed, "extracting below the quota misses it");
Check(game.Member(1).Extracted && !game.Member(2).Extracted, "only living players aboard are extracted");

var success = new LethalGame(rules, 2);
success.Start(Crew(2), rules);
LootItem gold = success.Place(LootKind.Trophy, 0, 0, 0);
success.Pick(1, gold.Id);
success.Bank(1);
success.SetAboard(1, true);
success.SetAboard(2, false);
success.Leave();
success.Finish();
Check(success.Result == ExpeditionResult.Success, "meeting the quota and extracting succeeds");
Check(!success.Member(2).Alive && !success.Member(2).Extracted, "players left behind are lost");

var wipe = new LethalGame(rules, 3);
wipe.Start(Crew(2), rules);
wipe.Kill(1, 0, 0, 0);
wipe.Kill(2, 0, 0, 0);
Check(wipe.Phase == ExpeditionPhase.Over && wipe.Result == ExpeditionResult.Wiped, "losing everyone wipes the crew");

var leaver = new LethalGame(rules, 4);
leaver.Start(Crew(2), rules);
LootItem held = leaver.Place(LootKind.Radio, 0, 0, 0);
leaver.Pick(1, held.Id);
leaver.Remove(1);
Check(held.Carrier == LootItem.Nobody && leaver.Members.Count == 1, "a player who leaves the room drops their loot");

var counts = new Dictionary<LootKind, int>();
var roller = new LethalGame(rules, 5);
for (int index = 0; index < 20000; index++)
{
    LootKind kind = roller.RandomKind();
    counts[kind] = counts.GetValueOrDefault(kind) + 1;
}

Check(counts[LootKind.Custard] > counts[LootKind.Trophy] * 5, "custard is far more common than trophies");
Check(Enum.GetValues<LootKind>().All(counts.ContainsKey), "every loot kind can appear");

var hosted = new LethalGame(rules, 6);
hosted.Start(new[] { (0, "Host"), (1, "Guest") }, rules);
LootItem lying = hosted.Place(LootKind.Radio, 0, 0, 0);
Check(!hosted.Carried(0).Any() && hosted.Weight(0) == 0f, "the host (id 0) carries nothing at the start");
Check(hosted.Bank(0) == 0 && hosted.Banked == 0, "loot on the ground is never banked for the host");
Check(hosted.Pick(0, lying.Id) == null && hosted.Carried(0).Single() == lying, "the host can pick up loot");

Check(Math.Abs(Loot.StaminaDrain(0f) * Loot.SprintSeconds - 1f) < 0.001f, "an empty-handed sprint lasts the full sprint time");
Check(Loot.StaminaDrain(20f) > Loot.StaminaDrain(0f) * 1.9f, "carrying twenty kilograms halves the sprint time");
Check(Loot.NoiseRadius(0f, true, false) > 20f, "sprinting can be heard from more than twenty metres");

var late = new LethalGame(rules, 7);
Check(!late.Join(1, "Early"), "nobody can join before the expedition starts");
late.Start(Crew(3), rules);
Check(late.Join(9, "Late") && late.Member(9) is { Alive: true }, "a late player joins a running expedition alive");
Check(!late.Join(9, "Late"), "a player cannot join twice");
Check(!late.Join(10, "Fifth"), "a full crew of four takes nobody else");

var company = new LethalCampaign(200, credits: 60);
Check(company.Day == 1 && company.Quota == 200 && company.Credits == 60, "a new company starts on day one with starting credits");
Check(company.EndDay(80) == DayOutcome.Continue && company.Day == 2 && company.Progress == 80 && company.Credits == 140, "a day banks loot into quota and credits");
Check(company.Spend(100) && company.Credits == 40 && !company.Spend(41) && !company.Spend(-1), "credits are spent and cannot go negative");
company.EndDay(50);
Check(company.Day == 3 && company.DaysLeft == 1, "the last day of the cycle is reported");
Check(company.EndDay(100) == DayOutcome.QuotaMet && company.Day == 1 && company.Cycle == 2 && company.Progress == 0, "meeting the quota starts a new cycle");
Check(company.Quota > 200, "the quota grows after it is met");
Check(company.Credits == 40 + 50 + 100 + 15, "overtime pays half of the surplus");
company.Upgrades.Add("teleporter");
company.EndDay(0);
company.EndDay(0);
Check(company.EndDay(0) == DayOutcome.Fired && company.Quota == 200 && company.Credits == 60 && company.Upgrades.Count == 0 && company.Cycle == 1,
    "missing the quota fires the crew and resets the company");

var porter = new LethalGame(rules, 8);
porter.Start(Crew(1), rules);
LootItem first = porter.Place(LootKind.Custard, 0, 0, 0);
LootItem second = porter.Place(LootKind.Radio, 0, 0, 0);
porter.Pick(1, first.Id);
porter.Pick(1, second.Id);
List<LootItem> shed = porter.DropAll(1, 10, 1, 10);
Check(shed.Count == 2 && !porter.Carried(1).Any() && porter.Member(1).Alive && first.X != second.X, "a teleport drops everything carried side by side and keeps the player alive");

var nest = new LethalGame(rules, 9);
nest.Start(Crew(1), rules);
LootItem shiny = nest.Place(LootKind.Trophy, 0, 0, 0);
Check(nest.Seize(shiny.Id, -100) && shiny.Carrier == -100 && !nest.Seize(shiny.Id, -101), "a monster can carry one free item");
Check(nest.Pick(1, shiny.Id) != null && !nest.Seize(shiny.Id, 1), "players cannot take an item a monster carries and player ids cannot seize");
Check(nest.Release(-100, 3, 0, 3) == shiny && shiny.Carrier == LootItem.Nobody && shiny.X == 3, "a monster drops its item where it stands");

var shop = new LethalCampaign(200, credits: 500);
StoreItem shotgun = LethalStore.Find("shot").Value;
StoreItem teleporter = LethalStore.Find("teleporter").Value;
Check(LethalStore.Find("Assault rifle")?.Weapon == "AKM Rifle" && LethalStore.Find("xx") == null && LethalStore.Find("sh") == null, "store items are found by id, name or a prefix of three letters");
Check(shop.Buy(1, shotgun, weaponsFree: true) == Purchase.Free && shop.Credits == 500, "weapons are free when the server allows them");
Check(shop.Buy(1, shotgun, false) == Purchase.Bought && shop.Credits == 340 && shop.Owns(1, shotgun) && !shop.Owns(2, shotgun), "a weapon belongs to its buyer");
Check(shop.Buy(1, shotgun, false) == Purchase.Owned && shop.Credits == 340, "a weapon cannot be bought twice");
Check(shop.Buy(2, teleporter, false) == Purchase.NoCredits && shop.Credits == 340, "an upgrade needs enough credits");
shop.EndDay(100);
Check(shop.Buy(2, teleporter, false) == Purchase.Bought && shop.Owns(1, teleporter), "an upgrade belongs to the whole ship");
Check(shop.Lose(1) && !shop.Owns(1, shotgun) && shop.Owns(1, teleporter) && !shop.Lose(1), "dying loses personal weapons but keeps ship upgrades");
shop.EndDay(0);
shop.EndDay(0);
Check(shop.Upgrades.Count == 0 && shop.Arsenal.Count == 0, "getting fired takes away weapons and upgrades");

Check(DayClock.Text(DayClock.Minute(0f)) == "7:40 AM" && DayClock.Text(DayClock.Minute(DayClock.DaySeconds)) == "12:00 AM", "a day runs from 7:40 AM to midnight");
Check(DayClock.MinuteLeft(DayClock.DaySeconds) == DayClock.StartMinute && DayClock.Stage(16 * 60) == DayStage.Afternoon && DayClock.Stage(23 * 60) == DayStage.Night, "time left maps to the clock and stages");
Check(Enumerable.Range(0, 1001).All(step => DayClock.Target(DayClock.Minute(step * 0.7f), Weather.Clear) <= 35), "without an eclipse at most 35 monsters are out");
Check(DayClock.Target(DayClock.StartMinute, Weather.Clear) < DayClock.Target(23 * 60, Weather.Clear), "more monsters come out later in the day");
Check(DayClock.Target(DayClock.StartMinute, Weather.Eclipsed, 40) >= 15 && DayClock.Target(23 * 60, Weather.Eclipsed, 50) == 50 &&
      DayClock.Target(23 * 60, Weather.Eclipsed, 38) == 38, "an eclipse brings monsters at once and up to its rolled cap");
var luck = new Random(9);
Check(Enumerable.Range(0, 500).Select(_ => DayClock.EclipseCap(luck)).All(cap => cap is >= 35 and <= 50), "an eclipse rolls between 35 and 50 monsters");
Check(DayClock.FloodLevel(DayClock.StartMinute) < -2f && Math.Abs(DayClock.FloodLevel(DayClock.FloodPeakMinute) - DayClock.FloodLevel(23 * 60)) < 0.001f && Math.Abs(DayClock.FloodLevel(23 * 60) - DayClock.FloodPeak) < 0.001f, "flood water peaks at 5 PM at rooftop height");
var exposure = new Exposure();
Check(!Enumerable.Range(0, 60).Any(_ => exposure.Step(0.1f, true, false)) && exposure.Step(1.5f, true, false), "quicksand kills after a few seconds");
exposure.Reset();
exposure.Step(3f, true, false);
exposure.Step(3f, false, false);
Check(exposure.Sink == 0f, "walking out of quicksand recovers");
Check(DayClock.Metal(LootKind.Battery) && !DayClock.Metal(LootKind.Custard), "metal loot attracts lightning");

var big = "{\"Kind\":\"state\",\"Text\":\"" + string.Concat(Enumerable.Range(0, 3000).Select(i => (char)('a' + new Random(i * 31).Next(26)))) + "\"}";
var parts = LethalChunks.Pack(big, 7, 200);
var assembler = new LethalChunks.Assembler();
string rebuilt = null;
bool done = false;
foreach (string part in parts.AsEnumerable().Reverse())
{
    done = assembler.Add(part, out rebuilt);
}
Check(parts.Count > 1 && parts.All(part => part.Length <= 220) && done && rebuilt == big, "large messages are split into small parts and rebuilt in any order");
Check(LethalChunks.Pack("{}", 1).Count == 1 && new LethalChunks.Assembler().Add("{}", out string plain) && plain == "{}", "small messages are sent as they are");

Console.WriteLine("Passed " + checks + " lethal checks.");
