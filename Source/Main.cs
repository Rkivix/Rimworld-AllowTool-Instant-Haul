using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AllowTool;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace AllowToolInstantHaul
{
    [StaticConstructorOnStartup]
    static class HarmonyPatches
    {
        static HarmonyPatches()
        {
            var harmony = new Harmony("doug.allowtool.instanthaul");
            harmony.PatchAll();
        }
    }
	
    [HarmonyPatch(typeof(Thing), "GetGizmos")]
    public static class Thing_GetGizmos_Patch
    {
        public static void Postfix(Thing __instance, ref IEnumerable<Gizmo> __result)
        {
	        if (DebugSettings.ShowDevGizmos)
	        {
		        __result = __result.Concat(new Command_Action
		        {
			        defaultLabel = "DEV: Teleport",
					hotKey = KeyBindingDefOf.Misc10,
                    action = delegate()
			        {
                        var targetParams = new TargetingParameters();
				        targetParams.canTargetLocations = true;
				        targetParams.canTargetSelf = false;
				        targetParams.canTargetPawns = false;
				        targetParams.canTargetFires = false;
				        targetParams.canTargetBuildings = true;
				        targetParams.canTargetItems = true;
                        targetParams.validator = target => true;
                        Find.Targeter.BeginTargeting(targetParams, lti =>
                        {
	                        foreach (var thing in Find.Selector.SelectedObjects.OfType<Thing>().ToArray())
	                        {
		                        if (thing.Spawned)
			                        thing.DeSpawn();

		                        if (thing is Pawn pawn)
		                        {
			                        if (Find.CurrentMap == pawn.Map)
				                        thing.Position = lti.Cell;
			                        else
			                        {
				                        pawn.teleporting = true;
				                        GenSpawn.Spawn(pawn, lti.Cell, Find.CurrentMap);
				                        pawn.teleporting = false;
			                        }

			                        pawn.Notify_Teleported();
		                        }
		                        else
			                        GenSpawn.Spawn(thing, lti.Cell, Find.CurrentMap);

		                        Find.Selector.Select(thing, false);
	                        }

	                        SoundDefOf.Broadshield_Startup.PlayOneShot(SoundInfo.InMap(__instance));
                        });
			        }
		        });
            }
        }
    }
	
    [HarmonyPatch(typeof(Designator_HaulUrgently), "DesignateThing")]
    public static class Designator_HaulUrgently_DesignateThing_Patch
    {
        private static readonly MethodInfo _noStorageBlockersInMethod;

        static Designator_HaulUrgently_DesignateThing_Patch()
        {
            _noStorageBlockersInMethod = AccessTools.Method(AccessTools.TypeByName("RimWorld.StoreUtility"), "NoStorageBlockersIn");
        }

        [HarmonyPrefix]
        [HarmonyAfter("UnlimitedHugs.AllowTool")]
        public static bool HaulInstantly(ref Thing thing)
        {
            /*var buildingCount = new Dictionary<Thing, int>();
            var buildingValue = new Dictionary<Thing, float>();
            foreach (var t in thing.Map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
            {
                if (t.Faction == Faction.OfPlayer)
                {
                    buildingValue[t] = buildingValue.GetValueSafe(t) + t.GetStatValue(StatDefOf.MarketValueIgnoreHp, true);
                    buildingCount[t] = buildingCount.GetValueSafe(t) + 1;
                }
            }
            
            Log.Message("Buildings:");
            foreach (var kv in buildingValue.OrderByDescending(t => t.Value).Take(20))
            {
                Log.Message($"{buildingCount[kv.Key]}x {kv.Key.def.defName}: {kv.Value}");
            }
            
            int num = -1;
            var allDefsListForReading = DefDatabase<TerrainDef>.AllDefsListForReading;
            foreach (var t in allDefsListForReading)
            {
                num = Math.Max(num, t.index);
            }

            var cachedTerrainMarketValueByName = new Dictionary<string, float>();
            foreach (var t in allDefsListForReading)
            {
                var s = t.GetStatValueAbstract(StatDefOf.MarketValue, null);
                cachedTerrainMarketValueByName[t.defName] = s;
            }

            var floorCount = new Dictionary<TerrainDef, int>();
            var floorValue = new Dictionary<TerrainDef, float>();
            var topGrid = thing.Map.terrainGrid.topGrid;
            var fogGrid = thing.Map.fogGrid.fogGrid;
            var size = thing.Map.Size;
            var i = 0;
            int num2 = size.x * size.z;
            while (i < num2)
            {
                if (!fogGrid[i])
                {
                    var t = topGrid[i];
                    floorValue[t] = floorValue.GetValueSafe(t) + cachedTerrainMarketValueByName[t.defName];
                    floorCount[t] = floorCount.GetValueSafe(t) + 1;
                }

                i++;
            }

            Log.Message("Floors:");
            foreach (var kv in floorValue.OrderByDescending(t => t.Value).Take(20))
            {
                Log.Message($"{floorCount[kv.Key]}x {kv.Key.defName}: {kv.Value}");
            }*/
            
            if (DebugSettings.godMode &&
                TryFindBestBetterStoreCellFor(thing, null, thing.Map, StoragePriority.Unstored, Faction.OfPlayer, out var target, true))
            {
                Map thingMap = thing.Map; // despawning loses Thing's Map

                if (thing.Spawned)
                    thing.DeSpawn();

                if (!GenPlace.TryPlaceThing(thing, target, thingMap, ThingPlaceMode.Direct))
                    thing.Position = target; // forcefully set position if stacking nicely failed

                return false;
            }

            return true;
        }

        public static bool TryFindBestBetterStoreCellFor(Thing t, Pawn carrier, Map map, StoragePriority currentPriority, Faction faction, out IntVec3 foundCell, bool needAccurateResult = true)
        {
	        List<SlotGroup> allGroupsListInPriorityOrder = map.haulDestinationManager.AllGroupsListInPriorityOrder;
	        if (allGroupsListInPriorityOrder.Count == 0)
	        {
		        foundCell = IntVec3.Invalid;
		        return false;
	        }
            StoragePriority storagePriority = currentPriority;
            float num = 2.14748365E+09f;
            IntVec3 result = IntVec3.Invalid;
            foreach (var slotGroup in allGroupsListInPriorityOrder)
            {
                StoragePriority priority = slotGroup.Settings.Priority;
                if (priority < storagePriority || priority <= currentPriority)
                    break;
                Thing thing = slotGroup.parent as Thing;
                if ((thing == null || thing.Faction == faction) && slotGroup.parent.HaulDestinationEnabled)
                {
	                TryFindBestBetterStoreCellForWorker(t, carrier, map, faction, slotGroup, needAccurateResult, ref result, ref num, ref storagePriority);
                }
            }
            if (!result.IsValid)
            {
                foundCell = IntVec3.Invalid;
                return false;
            }
            foundCell = result;
            return true;
        }

        private static void TryFindBestBetterStoreCellForWorker(Thing t, Pawn carrier, Map map, Faction faction, SlotGroup slotGroup, bool needAccurateResult, ref IntVec3 closestSlot, ref float closestDistSquared, ref StoragePriority foundPriority)
        {
            if (slotGroup == null)
            {
                return;
            }
            if (!slotGroup.Settings.AllowedToAccept(t))
            {
	            return;
            }
            IntVec3 a = t.SpawnedOrAnyParentSpawned ? t.PositionHeld : carrier.PositionHeld;
            int count = slotGroup.CellsList.Count;
            var num = needAccurateResult ? Mathf.FloorToInt(count * Rand.Range(0.005f, 0.018f)) : 0;
            for (int i = 0; i < count; i++)
            {
                var slot = slotGroup.CellsList[i];
                float distanceSquared = (a - slot).LengthHorizontalSquared;
                if (distanceSquared <= closestDistSquared && IsGoodStoreCell(slot, map, t, carrier, faction))
                {
                    closestSlot = slot;
                    closestDistSquared = distanceSquared;
                    foundPriority = slotGroup.Settings.Priority;
                    if (i >= num)
                    {
                        break;
                    }
                }
            }
        }

        public static bool IsGoodStoreCell(IntVec3 c, Map map, Thing t, Pawn carrier, Faction faction)
        {
            if (carrier != null && c.IsForbidden(carrier))
            {
                return false;
            }

            if (!(bool) _noStorageBlockersInMethod.Invoke(null, new object[] { c, map, t }))
            {
                Log.Warning("Storage blockers found at " + c + " for " + t);
                return false;
            }

            if (carrier != null)
            {
                if (!carrier.CanReserveNew(c))
                {
                    return false;
                }
            }
            else if (faction != null && map.reservationManager.IsReservedByAnyoneOf(c, faction))
            {
	            // Pawn Drone, ProjectRimFactory.Drones.Pawn_Drone, PRFDrone, Dorks
	            //Log.Warning("Pawn " + pawn + ", " + pawn.def.thingClass.FullName + ", " + pawn.def.defName + ", " + pawn.Faction + " already reserved " + c);
	            //return false;
            }
            if (c.ContainsStaticFire(map))
            {
                return false;
            }
            foreach (var thing in c.GetThingList(map))
            {
	            if (thing is IConstructible && GenConstruct.BlocksConstruction(thing, t))
	            {
		            return false;
	            }
            }
            if (carrier != null)
            {
	            Thing spawnedParentOrMe = t.SpawnedParentOrMe;
	            IntVec3 start;
	            if (spawnedParentOrMe != null)
	            {
		            if (spawnedParentOrMe != t && spawnedParentOrMe.def.hasInteractionCell)
		            {
			            start = spawnedParentOrMe.InteractionCell;
		            }
		            else
		            {
			            start = spawnedParentOrMe.Position;
		            }
	            }
	            else
	            {
		            start = carrier.PositionHeld;
	            }
	            if (!carrier.Map.reachability.CanReach(start, c, PathEndMode.ClosestTouch, TraverseParms.For(carrier, Danger.Deadly, TraverseMode.ByPawn, false, false, false, true)))
	            {
		            return false;
	            }
            }
            return true;
        }
    }
}
