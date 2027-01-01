namespace Content.Shared._SW.Holocomm;

/// <summary>Allows a radio source to provide its own display label without changing channel prototypes.</summary>
[ByRefEvent]
public record struct SWHolocommRadioLabelEvent(string Channel, string Label);
