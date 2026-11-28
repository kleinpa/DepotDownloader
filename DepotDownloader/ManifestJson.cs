// This file is subject to the terms and conditions defined
// in file 'LICENSE', which is part of this source code package.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using SteamKit2;

namespace DepotDownloader;

sealed class ManifestRunResult(uint appId, string branch)
{
    public uint AppId { get; } = appId;
    public string AppName { get; set; } = string.Empty;
    public string Branch { get; } = branch;
    public uint? BuildId { get; set; }
    public DateTimeOffset? TimeUpdated { get; set; }
    public List<(uint DepotId, uint ContainingAppId, string Branch, ulong ManifestId, DepotManifest Manifest)> Depots { get; } = [];

    public void WriteToFile(string outputPath)
    {
        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = Path.Combine(directory ?? string.Empty, $".{Path.GetFileName(fullPath)}.{Environment.ProcessId}.tmp");

        try
        {
            using (var stream = File.Create(tempPath))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
            {
                Indented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }))
            {
                WriteJson(writer);
            }

            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(tempPath);
            }
            catch
            {
                // Ignore temp file cleanup errors
            }

            throw;
        }
    }

    private void WriteJson(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteNumber("appId", AppId);
        writer.WriteString("name", AppName ?? string.Empty);
        writer.WriteString("branch", Branch);

        if (BuildId.HasValue)
        {
            writer.WriteNumber("buildId", BuildId.Value);
        }
        else
        {
            writer.WriteNull("buildId");
        }

        if (TimeUpdated.HasValue)
        {
            writer.WriteString("timeUpdated", TimeUpdated.Value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteNull("timeUpdated");
        }

        writer.WriteStartArray("depots");
        foreach (var (depotId, containingAppId, branch, manifestId, manifest) in Depots)
        {
            writer.WriteStartObject();
            writer.WriteNumber("depotId", depotId);
            writer.WriteNumber("containingAppId", containingAppId);
            writer.WriteString("branch", branch);
            writer.WriteString("manifestId", manifestId.ToString(CultureInfo.InvariantCulture));

            var creationUtc = manifest.CreationTime.Kind == DateTimeKind.Local
                ? manifest.CreationTime.ToUniversalTime()
                : DateTime.SpecifyKind(manifest.CreationTime, DateTimeKind.Utc);
            writer.WriteString("creationTime", creationUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));

            writer.WriteNumber("totalUncompressedSize", manifest.TotalUncompressedSize);
            writer.WriteNumber("totalCompressedSize", manifest.TotalCompressedSize);

            writer.WriteStartArray("files");
            if (manifest.Files != null)
            {
                foreach (var file in manifest.Files)
                {
                    writer.WriteStartObject();
                    writer.WriteString("path", file.FileName.Replace('\\', '/'));
                    writer.WriteNumber("size", file.TotalSize);
                    writer.WriteNumber("chunks", file.Chunks?.Count ?? 0);
                    if ((file.Flags & (EDepotFileFlag.Directory | EDepotFileFlag.Symlink)) == 0 && string.IsNullOrEmpty(file.LinkTarget))
                    {
                        writer.WriteString("sha1", file.FileHash != null ? Convert.ToHexStringLower(file.FileHash) : string.Empty);
                    }

                    writer.WriteNumber("flags", (int)file.Flags);
                    if (!string.IsNullOrEmpty(file.LinkTarget))
                    {
                        writer.WriteString("linkTarget", file.LinkTarget.Replace('\\', '/'));
                    }

                    writer.WriteEndObject();
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
