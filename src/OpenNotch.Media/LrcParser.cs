// SPDX-License-Identifier: MPL-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using OpenNotch.Core;

namespace OpenNotch.Media;

/// <summary>
/// Parser for standard and enhanced LRC synced lyric files ([mm:ss.xx] / [mm:ss.xxx])
/// supporting multiple timestamps per line, global [offset:ms] tags, and O(log n) binary search lookup.
/// </summary>
public static partial class LrcParser
{
    [GeneratedRegex(@"\[(?<min>\d{1,3}):(?<sec>\d{1,2})(?:[\.:](?<frac>\d{1,3}))?\]", RegexOptions.Compiled)]
    private static partial Regex TimestampRegex();

    [GeneratedRegex(@"^\[offset:(?<offset>[+-]?\d+)\]$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex OffsetTagRegex();

    [GeneratedRegex(@"^\[[a-zA-Z]{2,12}:.*\]$", RegexOptions.Compiled)]
    private static partial Regex MetadataTagRegex();

    /// <summary>
    /// Parses an LRC payload into a sorted list of <see cref="LyricLine"/> entries.
    /// </summary>
    public static IReadOnlyList<LyricLine> Parse(string? lrcContent)
    {
        if (string.IsNullOrWhiteSpace(lrcContent))
        {
            return [];
        }

        var rawEntries = new List<(TimeSpan Timestamp, int Order, string Text)>();
        var offsetMs = 0;
        var orderCounter = 0;

        using var reader = new StringReader(lrcContent);
        string? rawLine;
        while ((rawLine = reader.ReadLine()) is not null)
        {
            var trimmed = rawLine.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            var offsetMatch = OffsetTagRegex().Match(trimmed);
            if (offsetMatch.Success)
            {
                if (int.TryParse(offsetMatch.Groups["offset"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedOffset))
                {
                    offsetMs = parsedOffset;
                }

                continue;
            }

            var matches = TimestampRegex().Matches(trimmed);
            if (matches.Count == 0)
            {
                // Skip non-timestamped metadata tags like [ar:...], [ti:...], [al:...], [by:...]
                if (MetadataTagRegex().IsMatch(trimmed))
                {
                    continue;
                }

                continue;
            }

            var lyricText = TimestampRegex().Replace(trimmed, string.Empty).Trim();

            foreach (Match match in matches)
            {
                if (!TryParseTimestamp(match, out var ts))
                {
                    continue;
                }

                rawEntries.Add((ts, orderCounter++, lyricText));
            }
        }

        if (rawEntries.Count == 0)
        {
            return [];
        }

        var offset = TimeSpan.FromMilliseconds(offsetMs);
        var result = new List<LyricLine>(rawEntries.Count);

        foreach (var entry in rawEntries)
        {
            var adjusted = entry.Timestamp + offset;
            if (adjusted < TimeSpan.Zero)
            {
                adjusted = TimeSpan.Zero;
            }

            result.Add(new LyricLine(adjusted, entry.Text));
        }

        // Preserve original relative order when timestamps are identical
        var indexed = rawEntries
            .Select((e, i) => (Line: result[i], e.Order))
            .OrderBy(x => x.Line.Timestamp)
            .ThenBy(x => x.Order)
            .Select(x => x.Line)
            .ToList();

        return indexed;
    }

    /// <summary>
    /// Performs binary search to find the active lyric line index for the given playback position.
    /// Returns -1 if no line has been reached yet or if <paramref name="lines"/> is empty.
    /// </summary>
    public static int GetActiveLineIndex(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (lines.Count == 0 || position < lines[0].Timestamp)
        {
            return -1;
        }

        var low = 0;
        var high = lines.Count - 1;
        var best = -1;

        while (low <= high)
        {
            var mid = low + ((high - low) >> 1);
            var midTimestamp = lines[mid].Timestamp;

            if (midTimestamp <= position)
            {
                best = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return best;
    }

    private static bool TryParseTimestamp(Match match, out TimeSpan timestamp)
    {
        timestamp = TimeSpan.Zero;

        if (!int.TryParse(match.Groups["min"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) ||
            !int.TryParse(match.Groups["sec"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        var milliseconds = 0;
        var fracGroup = match.Groups["frac"];
        if (fracGroup.Success && fracGroup.Length > 0)
        {
            var fracStr = fracGroup.Value;
            if (!int.TryParse(fracStr, NumberStyles.None, CultureInfo.InvariantCulture, out var fracVal))
            {
                return false;
            }

            milliseconds = fracStr.Length switch
            {
                1 => fracVal * 100,
                2 => fracVal * 10,
                _ => fracVal
            };
        }

        timestamp = new TimeSpan(0, 0, minutes, seconds, milliseconds);
        return true;
    }
}
