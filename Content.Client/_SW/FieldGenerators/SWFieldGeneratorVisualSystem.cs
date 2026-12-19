using Content.Shared._SW.FieldGenerators;
using Robust.Client.GameObjects;
using Robust.Shared.GameStates;

namespace Content.Client._SW.FieldGenerators;

/// <summary>The generator's full-frame sprite follows its authoritative field state.</summary>
public sealed partial class SWFieldGeneratorVisualSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWFieldGeneratorComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SWFieldGeneratorComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnStartup(Entity<SWFieldGeneratorComponent> ent, ref ComponentStartup args) => Apply(ent);
    private void OnState(Entity<SWFieldGeneratorComponent> ent, ref AfterAutoHandleStateEvent args) => Apply(ent);

    private void Apply(Entity<SWFieldGeneratorComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;
        var state = ent.Comp.Particle ? "particle" : "ray";
        if (ent.Comp.Active)
            state += "-on";
        _sprite.LayerSetRsiState(new Entity<SpriteComponent?>(ent.Owner, sprite), 0, state);
    }
}
