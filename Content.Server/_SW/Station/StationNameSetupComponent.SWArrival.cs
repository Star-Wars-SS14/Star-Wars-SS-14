using Robust.Shared.Localization;

namespace Content.Server.Station.Components;

public sealed partial class StationNameSetupComponent
{
    [DataField("swArrivalMessage")]
    public LocId? SWArrivalMessage;
}
