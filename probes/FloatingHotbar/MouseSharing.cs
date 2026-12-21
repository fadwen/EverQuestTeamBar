namespace TeamBar;

internal sealed record MouseSharing
{
    public bool Enabled {get;init;}
    public bool ShowCursors {get;init;}=true;
    public string[] Excluded {get;init;}=[];
    internal bool Includes(string name)=>!Excluded.Contains(name,StringComparer.OrdinalIgnoreCase);
    internal MouseSharing WithIncluded(string name,bool included)=>this with {Excluded=included
        ? Excluded.Where(n=>!n.Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray()
        : Excluded.Append(name).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()};
    internal static void Validate(MouseSharing? value)
    {
        if(value is null || value.Excluded is not {Length:<=2048} || value.Excluded.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Check the mouse-sharing character list.");
    }
}
