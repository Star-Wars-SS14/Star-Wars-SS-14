using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Content.Shared._SW;
public sealed partial class SWSpeciesJobRequirement : JobRequirement
{
    [DataField]
    public List<ProtoId<SpeciesPrototype>>? AllowedSpecies = null;

    [DataField]
    public List<ProtoId<SpeciesPrototype>>? DisallowedSpecies = null;

    // Explicitly permits restricted species without limiting ordinary species.
    [DataField]
    public List<ProtoId<SpeciesPrototype>>? ExplicitlyAllowedSpecies;

    private static readonly IReadOnlyDictionary<string, TimeSpan> EmptyPlayTimes = new Dictionary<string, TimeSpan>();

    public static bool IsJobAllowed(IEntityManager entities, IPrototypeManager prototypes,
        JobPrototype job, HumanoidCharacterProfile? profile)
    {
        if (profile == null || !Content.Shared._SW.Species.SWSpeciesAccess.RequiresExplicitJobs(prototypes, profile.Species))
            return true;

        var requirements = entities.System<SharedRoleSystem>().GetRoleRequirements(job);
        if (requirements == null)
            return false;

        var explicitlyAllowed = false;
        foreach (var requirement in requirements)
        {
            if (requirement is not SWSpeciesJobRequirement speciesRequirement)
                continue;
            if (!speciesRequirement.Check(entities, prototypes, profile, EmptyPlayTimes, out _))
                return false;
            if ((speciesRequirement.AllowedSpecies?.Contains(profile.Species) ?? false) ||
                (speciesRequirement.ExplicitlyAllowedSpecies?.Contains(profile.Species) ?? false))
                explicitlyAllowed = true;
        }
        return explicitlyAllowed;
    }

    public override bool Check(IEntityManager entManager,
       IPrototypeManager protoManager,
       HumanoidCharacterProfile? profile,
       IReadOnlyDictionary<string, TimeSpan> playTimes,
       [NotNullWhen(false)] out FormattedMessage? reason)
    {
        if (profile == null)
        {
            reason = null;
            return true;
        }

        var species = profile.Species;

        var message = FormattedMessage.FromMarkupPermissive("");
        bool allowed = true;

        if (AllowedSpecies != null && !AllowedSpecies.Contains(species))
        {
            message.AddMarkupPermissive($"{Loc.GetString("sw-allowed-species")}\n");
            foreach (var speciesId in AllowedSpecies)
            {
                var proto = protoManager.Index(speciesId);
                message.AddMarkupPermissive($"- {Loc.GetString(proto.Name)}\n");
            }
            allowed = false;
        }

        if (DisallowedSpecies != null && DisallowedSpecies.Contains(species))
        {
            message.AddMarkupPermissive($"{Loc.GetString("sw-disallowed-species")}\n");
            foreach (var speciesId in DisallowedSpecies)
            {
                var proto = protoManager.Index(speciesId);
                message.AddMarkupPermissive($"- {Loc.GetString(proto.Name)}\n");
            }
            allowed = false;
        }
        reason = message;
        return allowed;
    }
}
