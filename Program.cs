using System.Text.Json;

try
{
    if (args.Length != 1)
        throw new ArgumentException("Pass one path to a JSON input file, such as sample.json.");
    string path = Path.GetFullPath(args[0]);
    using var data = JsonDocument.Parse(File.ReadAllText(path));
    CheckFields(data.RootElement);
    Console.WriteLine(JsonSerializer.Serialize(
        Analyze(data.RootElement),
        new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    return 0;
}
catch (Exception error) when (error is IOException or JsonException or FormatException
                               or ArgumentException or InvalidOperationException
                               or KeyNotFoundException or ArithmeticException)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}

static string RequiredText(JsonElement item, string property)
{
    string? value = item.GetProperty(property).GetString();
    if (string.IsNullOrWhiteSpace(value))
        throw new ArgumentException($"{property} needs a value.");
    return value;
}

static void CheckFields(JsonElement node)
{
    if (node.ValueKind == JsonValueKind.Array)
    {
        foreach (var item in node.EnumerateArray()) CheckFields(item);
    }
    else if (node.ValueKind == JsonValueKind.Object)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in node.EnumerateObject())
        {
            if (!keys.Add(field.Name)) throw new ArgumentException($"Duplicate field: {field.Name}");
            CheckFields(field.Value);
        }
    }
}

static object Analyze(JsonElement input)
{
    var events = new SortedDictionary<long, Boundary>();
    var speakerTotals = new SortedDictionary<string, long>(StringComparer.Ordinal);
    int segmentCount = 0;
    foreach (JsonElement item in input.GetProperty("segments").EnumerateArray())
    {
        string speaker = RequiredText(item, "speaker");
        long start = item.GetProperty("startMs").GetInt64();
        long end = item.GetProperty("endMs").GetInt64();
        if (start < 0 || start >= end)
            throw new ArgumentException($"Segment {segmentCount + 1} requires 0 <= startMs < endMs.");
        GetBoundary(events, start).Starting.Add(speaker);
        GetBoundary(events, end).Ending.Add(speaker);
        speakerTotals.TryAdd(speaker, 0);
        segmentCount++;
    }

    var overlaps = new List<Overlap>();
    var handoffGaps = new List<object>();
    int peak = 0;
    var active = new SortedDictionary<string, int>(StringComparer.Ordinal);
    Boundary? priorBoundary = null;
    long priorAt = 0;
    long covered = 0;
    long overlap = 0;
    long silence = 0;
    foreach (var (at, boundary) in events)
    {
        if (priorBoundary is not null)
        {
            long duration = at - priorAt;
            covered += active.Count > 0 ? duration : 0;
            foreach (string speaker in active.Keys)
                speakerTotals[speaker] += duration;
            if (active.Count > 1)
            {
                overlap += duration;
                string[] speakers = active.Keys.ToArray();
                if (overlaps.Count > 0 && overlaps[^1].EndMs == priorAt && overlaps[^1].Speakers.SequenceEqual(speakers))
                    overlaps[^1] = overlaps[^1] with { EndMs = at };
                else
                    overlaps.Add(new Overlap(priorAt, at, speakers));
            }
            if (active.Count == 0)
            {
                silence += duration;
                var from = priorBoundary.Ending.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                var to = boundary.Starting.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                if (from.Any(preceding => to.Any(following => preceding != following)))
                    handoffGaps.Add(new { StartMs = priorAt, EndMs = at, DurationMs = duration, FromSpeakers = from, ToSpeakers = to });
            }
        }

        foreach (string speaker in boundary.Ending)
        {
            if (active[speaker] == 1)
                active.Remove(speaker);
            else
                active[speaker]--;
        }
        foreach (string speaker in boundary.Starting)
            active[speaker] = active.TryGetValue(speaker, out int current) ? current + 1 : 1;
        peak = Math.Max(peak, active.Count);
        priorAt = at;
        priorBoundary = boundary;
    }

    return new
    {
        PeakSpeakers = peak, SegmentCount = segmentCount,
        SpeechMs = covered,
        OverlapMs = overlap,
        InternalSilenceMs = silence,
        HandoffGapCount = handoffGaps.Count,
        Speakers = speakerTotals.Select(pair => new { Speaker = pair.Key, SpeakingMs = pair.Value }),
        Overlaps = overlaps,
        HandoffGaps = handoffGaps
    };
}

static Boundary GetBoundary(SortedDictionary<long, Boundary> events, long time)
{
    if (!events.TryGetValue(time, out Boundary? boundary))
        events[time] = boundary = new Boundary();
    return boundary;
}

record Overlap(long StartMs, long EndMs, string[] Speakers);
class Boundary
{
    public List<string> Starting { get; } = [];
    public List<string> Ending { get; } = [];
}
