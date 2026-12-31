using Robust.Shared.Prototypes;

namespace Content.Server._SW.Administration;

/// <summary>
/// Grants the admin ghost an action that opens the subtle messages menu.
/// </summary>
[RegisterComponent]
public sealed partial class SWAdminSubtleMessageComponent : Component
{
    [DataField]
    public EntProtoId Action = "ActionSWAdminSubtleMessage";

    public EntityUid? ActionEntity;
}
