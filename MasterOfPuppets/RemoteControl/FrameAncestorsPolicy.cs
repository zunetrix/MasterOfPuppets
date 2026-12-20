using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets.RemoteControl;

/// <summary>
/// Builds the CSP <c>frame-ancestors</c> source list for the one page that may be embedded in an iframe on
/// another site (the public <c>/board</c>). The value goes straight into an HTTP header, so every entry is parsed
/// and re-serialized: anything that is not a plain scheme://host[:port] origin is dropped. Same rules as MidiBard's
/// song request page.
/// </summary>
internal static class FrameAncestorsPolicy {
    public const string None = "'none'";

    private const int MaxOrigins = 16;
    private static readonly char[] Separators = [' ', ',', ';', '\t', '\r', '\n'];

    private static readonly object CacheLock = new();
    private static string? _cachedInput;
    private static string _cachedPolicy = None;

    /// <summary>The frame-ancestors value for <paramref name="rawOrigins"/>, or <see cref="None"/> when nothing valid is set.</summary>
    public static string Build(string? rawOrigins) {
        rawOrigins ??= string.Empty;
        lock (CacheLock) {
            if (string.Equals(rawOrigins, _cachedInput, StringComparison.Ordinal))
                return _cachedPolicy;

            var origins = ParseOrigins(rawOrigins);
            _cachedPolicy = origins.Count == 0 ? None : string.Join(' ', origins);
            _cachedInput = rawOrigins;
            return _cachedPolicy;
        }
    }

    /// <summary>Parses a free-form list (space, comma, semicolon or newline separated); invalid entries are skipped.</summary>
    public static List<string> ParseOrigins(string? rawOrigins) {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(rawOrigins))
            return result;

        foreach (var entry in rawOrigins.Split(Separators, StringSplitOptions.RemoveEmptyEntries)) {
            if (!TryNormalizeOrigin(entry, out var origin))
                continue;
            if (!result.Contains(origin, StringComparer.OrdinalIgnoreCase))
                result.Add(origin);
            if (result.Count >= MaxOrigins)
                break;
        }

        return result;
    }

    /// <summary>
    /// Accepts https://host[:port], https://*.host (wildcard only as the leftmost label) and http:// only for
    /// localhost / 127.0.0.1. A path is tolerated but dropped ("https://site.app/" → "https://site.app").
    /// </summary>
    public static bool TryNormalizeOrigin(string entry, out string origin) {
        origin = string.Empty;
        entry = entry.Trim().TrimEnd('/');
        if (entry.Length == 0 || entry.Length > 253)
            return false;

        // nothing that could break out of the header or the directive
        foreach (var c in entry) {
            if (c <= ' ' || c >= 0x7F || c is '\'' or '"' or ';' or ',' or '\\' or '<' or '>')
                return false;
        }

        // Uri cannot parse "*." hosts: swap the wildcard for a placeholder label
        const string wildcardPrefix = "*.";
        const string placeholder = "wildcard-placeholder.";
        var schemeEnd = entry.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd <= 0)
            return false;

        var afterScheme = entry[(schemeEnd + 3)..];
        var wildcard = afterScheme.StartsWith(wildcardPrefix, StringComparison.Ordinal);
        var parseable = wildcard
            ? entry[..(schemeEnd + 3)] + placeholder + afterScheme[wildcardPrefix.Length..]
            : entry;

        if (!Uri.TryCreate(parseable, UriKind.Absolute, out var uri))
            return false;
        if (uri.HostNameType != UriHostNameType.Dns && uri.HostNameType != UriHostNameType.IPv4)
            return false;
        if (!string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return false;

        var host = uri.IdnHost.ToLowerInvariant();
        var isLocal = host is "localhost" or "127.0.0.1";
        var schemeOk = uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && isLocal && !wildcard);
        if (!schemeOk)
            return false;

        if (wildcard) {
            host = host[placeholder.Length..];
            // "*.com" would let every site on a TLD in
            if (!host.Contains('.'))
                return false;
            host = "*." + host;
        }

        origin = uri.Scheme + "://" + host + (uri.IsDefaultPort ? string.Empty : ":" + uri.Port);
        return true;
    }
}
