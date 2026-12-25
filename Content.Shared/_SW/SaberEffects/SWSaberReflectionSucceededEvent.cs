using System.Numerics;
using Robust.Shared.Map;
using Content.Shared.Weapons.Reflect;

namespace Content.Shared._SW.SaberEffects;

[ByRefEvent]
public readonly record struct SWSaberReflectionSucceededEvent(
    MapCoordinates? Contact, Vector2 Incoming, Vector2 Outgoing, ReflectType Type);
