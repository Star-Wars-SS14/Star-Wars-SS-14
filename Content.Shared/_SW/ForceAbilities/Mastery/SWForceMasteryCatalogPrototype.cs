using Content.Shared.Actions.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._SW.ForceAbilities.Mastery;

[Prototype("swForceMasteryCatalog")]
public sealed partial class SWForceMasteryCatalogPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public int Budget { get; private set; }

    [DataField(required: true)]
    public List<SWForceMasteryAbility> Abilities { get; private set; } = new();
}

[DataDefinition]
public sealed partial class SWForceMasteryAbility
{
    [DataField(required: true)]
    public EntProtoId<ActionComponent> Action { get; private set; }

    [DataField(required: true)]
    public int Cost { get; private set; }

    [DataField]
    public SWForceMasterySide? Side { get; private set; }

    [DataField]
    public LocId? Description { get; private set; }

    // Some existing abilities attach their own action when initialized.
    [DataField]
    public ComponentRegistry Components { get; private set; } = new();
}
