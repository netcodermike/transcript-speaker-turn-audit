# Transcript Speaker Turn Audit

Inspect synthetic transcript segments for overlaps, handoff gaps, and speaking time by narrator.

![Excerpt of the sample command output](docs/demo.webp)

## Run

Install the .NET 8 SDK and run these commands from the repository root.

```sh
dotnet build --nologo -c Release
dotnet bin/Release/net8.0/App.dll sample.json
```

## Input and rules

Supply a `segments` array of `speaker`, `startMs`, and `endMs` records. Positions are integer milliseconds from the start of the timeline. Each start must be nonnegative and precede its end. Segments can arrive in any order.

The audit combines overlapping segments from the same speaker for that speaker’s total. It records intervals where at least two distinct speakers are active and counts those intervals once in overall overlap time. It reports positive internal gaps bracketed by different speakers as handoff gaps. A pause that resumes with only the same speaker contributes to internal silence. The audit excludes leading and trailing silence beyond the supplied segments.

The sample contains only invented narrator labels and time ranges.


## Verify

After building, run `python check.py` with Python 3.11 or newer.
The checks cover the sample, edge cases, and invalid inputs.

## Report field `peakSpeakers`

Largest number of distinct speakers active at once. Overlapping segments by one speaker count once.

Every JSON object must have unique field names, including nested records.
