using System.Text.Json.Nodes;

namespace PhoenixReadCopilot.Core.Compatibility;

/// <summary>
/// 历史版本持久化 JSON 字段迁移器（数个版本后可直接删除整个 Compatibility 目录及调用点）.
/// </summary>
public static class LegacyJsonMigrator
{
    /// <summary>
    /// 迁移旧版 History/*.json（episodeNumber -> itemNumber）.
    /// </summary>
    public static (string Json, bool Migrated) MigrateHistoryIndexJson(string json)
    {
        if (
            string.IsNullOrWhiteSpace(json)
            || !json.Contains("episodeNumber", StringComparison.OrdinalIgnoreCase)
        )
        {
            return (json, false);
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch
        {
            return (json, false);
        }

        if (root is not JsonArray array)
        {
            return (json, false);
        }

        bool changed = false;
        foreach (JsonNode? node in array)
        {
            if (node is JsonObject obj && RenameProperty(obj, "episodeNumber", "itemNumber"))
            {
                changed = true;
            }
        }

        return changed ? (root.ToJsonString(), true) : (json, false);
    }

    /// <summary>
    /// 迁移旧版 Downloads/*/metadata.json（totalEpisodeCount -> totalItemCount，episodes[].index -> itemNumber，episodes[].videoId -> itemId）.
    /// </summary>
    public static (string Json, bool Migrated) MigrateLocalMediaMetadataJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (json, false);
        }

        bool hasLegacyToken =
            json.Contains("totalEpisodeCount", StringComparison.OrdinalIgnoreCase)
            || json.Contains("\"episodes\"", StringComparison.OrdinalIgnoreCase)
            || json.Contains("\"index\"", StringComparison.OrdinalIgnoreCase)
            || json.Contains("\"videoId\"", StringComparison.OrdinalIgnoreCase);

        if (!hasLegacyToken)
        {
            return (json, false);
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch
        {
            return (json, false);
        }

        if (root is not JsonObject obj)
        {
            return (json, false);
        }

        bool changed = RenameProperty(obj, "totalEpisodeCount", "totalItemCount");

        if (RenameProperty(obj, "episodes", "items"))
        {
            changed = true;
        }

        if (
            TryGetPropertyIgnoreCase(obj, "items", out _, out JsonNode? itemsNode)
            && itemsNode is JsonArray items
        )
        {
            foreach (JsonNode? itemNode in items)
            {
                if (itemNode is JsonObject itemObj)
                {
                    if (RenameProperty(itemObj, "index", "itemNumber"))
                    {
                        changed = true;
                    }

                    if (RenameProperty(itemObj, "videoId", "itemId"))
                    {
                        changed = true;
                    }
                }
            }
        }

        if (changed)
        {
            if (TryGetPropertyIgnoreCase(obj, "version", out string versionKey, out _))
            {
                obj[versionKey] = 2;
            }
            else
            {
                obj["version"] = 2;
            }

            return (obj.ToJsonString(), true);
        }

        return (json, false);
    }

    /// <summary>
    /// 迁移旧版 Statistics/*.json（watchedEpisodeIds -> watchedVideoIds）.
    /// </summary>
    public static (string Json, bool Migrated) MigrateStatisticsJson(string json)
    {
        if (
            string.IsNullOrWhiteSpace(json)
            || !json.Contains("watchedEpisodeIds", StringComparison.OrdinalIgnoreCase)
        )
        {
            return (json, false);
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch
        {
            return (json, false);
        }

        bool changed = RenamePropertyRecursive(root, "watchedEpisodeIds", "watchedVideoIds");
        return changed && root is not null ? (root.ToJsonString(), true) : (json, false);
    }

    private static bool RenamePropertyRecursive(JsonNode? node, string oldName, string newName)
    {
        bool changed = false;
        if (node is JsonObject obj)
        {
            if (RenameProperty(obj, oldName, newName))
            {
                changed = true;
            }

            foreach (KeyValuePair<string, JsonNode?> kv in obj)
            {
                if (RenamePropertyRecursive(kv.Value, oldName, newName))
                {
                    changed = true;
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? item in array)
            {
                if (RenamePropertyRecursive(item, oldName, newName))
                {
                    changed = true;
                }
            }
        }

        return changed;
    }

    private static bool RenameProperty(JsonObject obj, string oldName, string newName)
    {
        if (TryGetPropertyIgnoreCase(obj, newName, out _, out _))
        {
            if (TryGetPropertyIgnoreCase(obj, oldName, out string redundantKey, out _))
            {
                obj.Remove(redundantKey);
                return true;
            }

            return false;
        }

        if (!TryGetPropertyIgnoreCase(obj, oldName, out string actualOldKey, out JsonNode? value))
        {
            return false;
        }

        obj.Remove(actualOldKey);
        obj[newName] = value;
        return true;
    }

    private static bool TryGetPropertyIgnoreCase(
        JsonObject obj,
        string name,
        out string actualKey,
        out JsonNode? value
    )
    {
        foreach (KeyValuePair<string, JsonNode?> kv in obj)
        {
            if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                actualKey = kv.Key;
                value = kv.Value;
                return true;
            }
        }

        actualKey = string.Empty;
        value = null;
        return false;
    }
}
