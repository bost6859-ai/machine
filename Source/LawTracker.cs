using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace LeyVerde
{
    public class Jailed : IExposable
    {
        public Pawn pawn;
        public int releaseTick;
        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref releaseTick, "releaseTick");
        }
    }

    public class LawTracker : GameComponent
    {
        int inspectionTick = -1;
        bool trafficking;
        List<Jailed> jailed = new List<Jailed>();

        public LawTracker(Game game) { }

        public static LawTracker Instance => Current.Game.GetComponent<LawTracker>();

        public void NoteTrafficking() { trafficking = true; }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref inspectionTick, "inspectionTick", -1);
            Scribe_Values.Look(ref trafficking, "trafficking");
            Scribe_Collections.Look(ref jailed, "jailed", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && jailed == null) jailed = new List<Jailed>();
        }

        public override void FinalizeInit() { EnsureFaction(LV_DefOf.LV_Law); EnsureFaction(LV_DefOf.LV_BlackMarket); }

        static void EnsureFaction(FactionDef def)
        {
            if (Find.World == null || Find.FactionManager.FirstFactionOfDef(def) != null) return;
            Faction f = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def));
            Find.FactionManager.Add(f);
        }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % 2500 != 0) return;
            Check();
        }

        void Check()
        {
            int now = Find.TickManager.TicksGame;

            for (int i = jailed.Count - 1; i >= 0; i--)
                if (now >= jailed[i].releaseTick && Release(jailed[i])) jailed.RemoveAt(i);

            if (Find.AnyPlayerHomeMap == null) return;

            Regulation.Count(out int plants, out float kg);
            bool over = plants > LeyVerdeMod.S.maxPlants || kg > LeyVerdeMod.S.maxKg;

            if (inspectionTick < 0)
            {
                if (over || trafficking)
                {
                    float days = LeyVerdeMod.S.warnDays * Rand.Range(0.7f, 1.3f);
                    inspectionTick = now + (int)(days * 60000f);
                    Find.LetterStack.ReceiveLetter("Sospechas de la Guardia Agrícola",
                        "La Guardia Agrícola sospecha de tu colonia (plantas reguladas: " + plants + "/" + LeyVerdeMod.S.maxPlants +
                        ", producto: " + kg.ToString("F2") + "/" + LeyVerdeMod.S.maxKg.ToString("F1") +
                        " kg). Inspeccionarán en aproximadamente " + days.ToString("F1") +
                        " días. Si para entonces sigues pasado del límite, habrá consecuencias.",
                        LetterDefOf.NegativeEvent);
                }
            }
            else if (now >= inspectionTick)
            {
                Inspect(plants, kg, over);
            }
        }

        void Inspect(int plants, float kg, bool over)
        {
            Map map = Find.AnyPlayerHomeMap;
            Faction law = Find.FactionManager.FirstFactionOfDef(LV_DefOf.LV_Law);
            bool guilty = over || trafficking;
            inspectionTick = -1;

            if (!guilty)
            {
                Find.LetterStack.ReceiveLetter("Inspección sin hallazgos",
                    "La Guardia Agrícola revisó tu colonia y no encontró nada fuera de la ley. Esta vez te salvaste.",
                    LetterDefOf.NeutralEvent);
                return;
            }
            trafficking = false;

            // Confiscar todo el producto regulado.
            int seizedItems = 0;
            foreach (Thing t in Regulation.RegulatedItems())
            {
                seizedItems += t.stackCount;
                t.Destroy();
            }

            // Destruir cultivos por encima del límite.
            int destroyedPlants = 0;
            var crops = Regulation.RegulatedCrops().InRandomOrder().ToList();
            for (int i = LeyVerdeMod.S.maxPlants; i < crops.Count; i++)
            {
                crops[i].Destroy();
                destroyedPlants++;
            }

            // Multa.
            int remaining = LeyVerdeMod.S.fineSilver;
            foreach (Thing s in map.listerThings.ThingsOfDef(ThingDefOf.Silver).ToList())
            {
                if (remaining <= 0) break;
                int n = Mathf.Min(s.stackCount, remaining);
                s.SplitOff(n).Destroy();
                remaining -= n;
            }

            if (law != null)
                law.TryAffectGoodwillWith(Faction.OfPlayer, -15, true, false);

            // Arresto: el colono con más habilidad de plantas. Nunca se llevan al último colono.
            Pawn arrested = null;
            var colonists = map.mapPawns.FreeColonistsSpawned;
            if (colonists.Count > 1)
                arrested = colonists.OrderByDescending(p => p.skills?.GetSkill(SkillDefOf.Plants).Level ?? 0).First();

            string text = "La Guardia Agrícola inspeccionó tu colonia y encontró violaciones a la ley.\n\n" +
                          "- Producto confiscado: " + seizedItems + " unidades\n" +
                          "- Cultivos destruidos: " + destroyedPlants + "\n" +
                          "- Multa: hasta " + LeyVerdeMod.S.fineSilver + " de plata\n";

            if (arrested != null)
            {
                text += "- " + arrested.LabelShort + " fue arrestado/a y estará preso/a " + LeyVerdeMod.S.jailDays.ToString("F1") + " días.";
                SendOfficersAndArrest(arrested, map, law);
            }
            else
            {
                text += "- Solo tienes un colono, así que no hubo arresto.";
            }

            Find.LetterStack.ReceiveLetter("¡Te descubrieron!", text, LetterDefOf.ThreatBig);
        }

        void SendOfficersAndArrest(Pawn target, Map map, Faction law)
        {
            if (law != null)
            {
                var officers = new List<Pawn>();
                for (int i = 0; i < 3; i++)
                {
                    Pawn o = PawnGenerator.GeneratePawn(LV_DefOf.Town_Guard, law);
                    GenSpawn.Spawn(o, CellFinder.RandomClosewalkCellNear(target.Position, map, 4), map);
                    officers.Add(o);
                }
                LordMaker.MakeNewLord(law, new LordJob_ExitMapBest(LocomotionUrgency.Walk), map, officers);
            }

            target.carryTracker?.TryDropCarriedThing(target.Position, ThingPlaceMode.Near, out Thing _);
            target.DeSpawn();
            Find.WorldPawns.PassToWorld(target, PawnDiscardDecideMode.KeepForever);
            jailed.Add(new Jailed
            {
                pawn = target,
                releaseTick = Find.TickManager.TicksGame + (int)(LeyVerdeMod.S.jailDays * 60000f)
            });
        }

        bool Release(Jailed j)
        {
            if (j.pawn == null || j.pawn.Destroyed) return true;
            Map map = Find.AnyPlayerHomeMap;
            if (map == null) return false;

            if (!CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c),
                    map, CellFinder.EdgeRoadChance_Neutral, out IntVec3 spot))
                spot = DropCellFinder.RandomDropSpot(map);

            if (Find.WorldPawns.Contains(j.pawn)) Find.WorldPawns.RemovePawn(j.pawn);
            GenSpawn.Spawn(j.pawn, spot, map);
            j.pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(LV_DefOf.LV_Jailed);
            Find.LetterStack.ReceiveLetter("Liberado de la cárcel",
                j.pawn.LabelShort + " cumplió su condena y volvió a la colonia.",
                LetterDefOf.PositiveEvent, j.pawn);
            return true;
        }
    }
}
