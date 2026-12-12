using Robust.Shared.Configuration;

namespace Content.Shared.CCVar;

public sealed partial class SWVars
{
    /// <summary>Allow a one-round map override from authoring saves on a non-advertised test server.</summary>
    public static readonly CVarDef<bool> ZDraftTestRounds =
        CVarDef.Create("sw.z_draft_test_rounds", false, CVar.SERVERONLY);
}
