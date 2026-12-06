using System.Reflection;
using HarmonyLib;

namespace HostResync.Infrastructure;

internal static class PatchCatalog
{
	private sealed record Outcome(ResyncPatchAttribute Meta, Type PatchClass, IReadOnlyList<MethodBase> Targets, Exception? Error);

	public static void ApplyAll(Harmony harmony)
	{
		Type[] candidates = AccessTools.GetTypesFromAssembly(typeof(PatchCatalog).Assembly);
		List<(Type Type, ResyncPatchAttribute Meta)> declared = candidates
			.Select(type => (Type: type, Meta: type.GetCustomAttribute<ResyncPatchAttribute>()))
			.Where(entry => entry.Meta != null)
			.Select(entry => (entry.Type, entry.Meta!))
			.ToList();

		ReportMalformed(candidates, declared);

		List<Outcome> outcomes = declared.Select(entry => Apply(harmony, entry.Type, entry.Meta)).ToList();
		foreach (Outcome outcome in outcomes.Where(outcome => outcome.Error != null))
		{
			string message = $"Patch {outcome.Meta.Id} ({outcome.PatchClass.Name}) failed: {outcome.Error!.Message}";
			if (outcome.Meta.Optional)
			{
				ModLog.Info(message);
			}
			else
			{
				ModLog.Error(message);
				Features.Disable(outcome.Meta.Feature, $"patch {outcome.Meta.Id} did not apply");
			}
		}

		int applied = outcomes.Count(outcome => outcome.Error == null);
		int targets = outcomes.Sum(outcome => outcome.Targets.Count);
		ModLog.Info($"Applied {applied}/{outcomes.Count} patches on {targets} targets.");
		ReportSharedTargets(outcomes.Where(outcome => outcome.Error == null));
	}

	private static Outcome Apply(Harmony harmony, Type patchClass, ResyncPatchAttribute meta)
	{
		try
		{
			List<MethodInfo> targets = harmony.CreateClassProcessor(patchClass).Patch() ?? [];
			return targets.Count == 0
				? new Outcome(meta, patchClass, [], new InvalidOperationException("no target method was patched"))
				: new Outcome(meta, patchClass, targets, null);
		}
		catch (Exception ex)
		{
			return new Outcome(meta, patchClass, [], ex.InnerException ?? ex);
		}
	}

	private static void ReportMalformed(Type[] candidates, List<(Type Type, ResyncPatchAttribute Meta)> declared)
	{
		foreach (IGrouping<string, (Type Type, ResyncPatchAttribute Meta)> duplicate in declared.GroupBy(entry => entry.Meta.Id).Where(group => group.Count() > 1))
		{
			ModLog.Error($"Patch id {duplicate.Key} is declared by {string.Join(", ", duplicate.Select(entry => entry.Type.Name))}.");
		}

		foreach (Type undeclared in candidates.Where(type => type.IsDefined(typeof(HarmonyPatch), false) && !type.IsDefined(typeof(ResyncPatchAttribute), false)))
		{
			ModLog.Error($"{undeclared.Name} has [HarmonyPatch] but no [ResyncPatch]; it is not applied.");
		}
	}

	private static void ReportSharedTargets(IEnumerable<Outcome> outcomes)
	{
		foreach (Outcome outcome in outcomes)
		{
			foreach (MethodBase target in outcome.Targets)
			{
				HarmonyLib.Patches? info = Harmony.GetPatchInfo(target);
				if (info == null || info.Owners.All(owner => owner == ModInfo.HarmonyId))
				{
					continue;
				}

				string foreignOwners = string.Join(", ", info.Owners.Where(owner => owner != ModInfo.HarmonyId));
				ModLog.Info($"Shared target {Describe(target)} (patch {outcome.Meta.Id}) with: {foreignOwners}.");
				if (outcome.Meta.CanSkipOriginal)
				{
					WarnAboutLaterPrefixes(target, info, outcome.Meta.Id);
				}
			}
		}
	}

	private static void WarnAboutLaterPrefixes(MethodBase target, HarmonyLib.Patches info, string patchId)
	{
		List<Patch> ordered = info.Prefixes
			.OrderByDescending(prefix => prefix.priority)
			.ThenBy(prefix => prefix.index)
			.ToList();
		int ours = ordered.FindIndex(prefix => prefix.owner == ModInfo.HarmonyId);
		foreach (Patch later in ordered.Skip(ours + 1).Where(prefix => prefix.owner != ModInfo.HarmonyId))
		{
			ModLog.Warn($"Prefix {later.PatchMethod.DeclaringType?.Name}.{later.PatchMethod.Name} from {later.owner} runs after the skipping prefix {patchId} on {Describe(target)}.");
		}
	}

	private static string Describe(MethodBase method) => $"{method.DeclaringType?.Name}.{method.Name}";
}
