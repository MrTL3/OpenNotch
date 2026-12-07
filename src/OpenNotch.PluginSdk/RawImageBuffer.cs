// SPDX-License-Identifier: Apache-2.0
namespace OpenNotch.PluginSdk;

public enum RawImagePixelFormat
{
    Bgra32,
    EncodedBytes
}

/// <summary>
/// Framework-agnostic immutable image payload transferred between headless services and UI renderers.
/// </summary>
public sealed record RawImageBuffer(
    byte[] Data,
    int Width,
    int Height,
    int Stride,
    RawImagePixelFormat Format,
    string? ContentType = null)
{
    public bool IsEmpty => Data is null || Data.Length == 0;
}
