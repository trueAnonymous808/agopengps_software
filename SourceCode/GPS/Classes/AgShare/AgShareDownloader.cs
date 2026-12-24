using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AgLibrary.Logging;
using AgOpenGPS.Classes.AgShare.Helpers;
using AgOpenGPS.Core.AgShare;
using AgOpenGPS.Core.AgShare.Models;
using AgOpenGPS.IO;

namespace AgOpenGPS
{
    /// <summary>
    /// Central helper class for downloading, parsing and saving AgShare fields locally.
    /// </summary>
    public class AgShareDownloader
    {
        private readonly AgShareClient _client;

        public AgShareDownloader(AgShareClient client)
        {
            _client = client;
        }

        /// <summary>The folder a cloud field gets here: its name without the characters a folder cannot have.</summary>
        public static string LocalDir(string name) => Path.Combine(RegistrySettings.fieldsDirectory, FolderName(name));

        public static string FolderName(string name)
        {
            string safe = string.Concat((name ?? "").Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.', ' ');
            return safe.Length > 0 ? safe : "AgShare";
        }

        // Downloads a field and saves it to disk: into the given folder, or one of its own name
        public async Task<bool> DownloadAndSaveAsync(Guid fieldId, string intoDir = null)
        {
            try
            {
                var result = await _client.DownloadFieldAsync(fieldId);

                if (!result.IsSuccessful)
                {
                    Log.EventWriter($"[AgShare] Download failed for fieldId={fieldId}: Failed to deserialize field data");
                    return false;
                }

                // Parse DTO - validation is now done inside Parse method
                var model = AgShareFieldParser.Parse(result.Data);

                string fieldDir = intoDir ?? LocalDir(model.Name);
                FieldFileWriter.WriteAllFiles(model, fieldDir);
                // from here on a change made on this computer shows
                AgShareSyncStore.Save(fieldDir, AgShareUploader.LocalState(fieldDir, model.FieldId));
                return true;
            }
            catch (Exception ex)
            {
                Log.EventWriter($"[AgShare] Download failed for fieldId={fieldId}: {ex.GetType().Name} - {ex.Message}");
                Log.EventWriter(ex.StackTrace);
                return false;
            }
        }

        // Retrieves a list of user-owned fields
        public async Task<List<GetOwnFieldDto>> GetOwnFieldsAsync()
        {
            var result = await _client.GetOwnFieldsAsync();

            if (!result.IsSuccessful)
            {
                Log.EventWriter($"[AgShare] Download own fields failed");
                return null;
            }

            return result.Data;
        }

        // Downloads a field DTO for preview only
        public async Task<GetFieldDto> DownloadFieldPreviewAsync(Guid fieldId)
        {
            try
            {
                var result = await _client.DownloadFieldAsync(fieldId);

                if (!result.IsSuccessful)
                {
                    Log.EventWriter($"[AgShare] Preview download failed for fieldId={fieldId}: Failed to deserialize field data");
                    return null;
                }

                // Validation is done in Parse method
                // If validation fails, the outer catch will handle it
                AgShareFieldParser.Parse(result.Data);

                return result.Data;
            }
            catch (Exception ex)
            {
                Log.EventWriter($"[AgShare] Preview download failed for fieldId={fieldId}: {ex.GetType().Name} - {ex.Message}");
                return null;
            }
        }
        public async Task<(int Downloaded, int Skipped, int Failed)> DownloadAllAsync(
            bool forceOverwrite = false,
            IProgress<int> progress = null)
        {
            var fields = await GetOwnFieldsAsync();

            if (fields == null || fields.Count == 0)
            {
                Log.EventWriter("[AgShare] DownloadAll: No fields available to download");
                return (0, 0, 0);
            }

            int skipped = 0, downloaded = 0, failed = 0;

            foreach (var field in fields)
            {
                try
                {
                    // Validate field metadata
                    if (field == null || string.IsNullOrWhiteSpace(field.Name))
                    {
                        Log.EventWriter($"[AgShare] DownloadAll: Skipping field with invalid name");
                        failed++;
                        continue;
                    }

                    string dir = LocalDir(field.Name);
                    bool alreadyExists = HasLocalField(dir, field.Id);

                    if (alreadyExists && !forceOverwrite)
                    {
                        Log.EventWriter($"[AgShare] DownloadAll: Skipping field {field.Name} (ID: {field.Id}) - already exists");
                        skipped++;
                    }
                    else
                    {
                        var preview = await DownloadFieldPreviewAsync(field.Id);
                        if (preview != null)
                        {
                            var model = AgShareFieldParser.Parse(preview);

                            // Extra validation before writing
                            if (model != null && !string.IsNullOrWhiteSpace(model.Name))
                            {
                                FieldFileWriter.WriteAllFiles(model, dir);
                                downloaded++;
                            }
                            else
                            {
                                Log.EventWriter($"[AgShare] DownloadAll: Failed to parse field {field.Name} (ID: {field.Id})");
                                failed++;
                            }
                        }
                        else
                        {
                            Log.EventWriter($"[AgShare] DownloadAll: Failed to download field {field.Name} (ID: {field.Id})");
                            failed++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.EventWriter($"[AgShare] DownloadAll: Error processing field {field?.Name ?? "unknown"}: {ex.GetType().Name} - {ex.Message}");
                    failed++;
                }

                progress?.Report(downloaded + skipped + failed);
            }

            if (failed > 0)
            {
                Log.EventWriter($"[AgShare] DownloadAll completed: {downloaded} downloaded, {skipped} skipped, {failed} failed");
            }

            return (downloaded, skipped, failed);
        }

        /// <summary>
        /// Whether the folder already holds a field: this one, or another of the same name (made here and never
        /// shared, for instance). Only "force overwrite" may replace that one's boundary, lines and origin.
        /// </summary>
        public static bool HasLocalField(string dir, Guid id)
        {
            if (File.Exists(Path.Combine(dir, "Field.txt"))) return true;
            string agsharePath = Path.Combine(dir, "agshare.txt");
            try
            {
                return File.Exists(agsharePath) && Guid.TryParse(File.ReadAllText(agsharePath).Trim(), out Guid guid) && guid == id;
            }
            catch (IOException)
            {
                return true;
            }
        }

    }

    /// <summary>
    /// Utility class that writes a ParsedField to standard AgOpenGPS-compatible files.
    /// Uses static IO classes from GPS\IO for consistent file formatting.
    /// </summary>
    public static class FieldFileWriter
    {
        // Writes all files required for a field using static IO classes
        public static void WriteAllFiles(ParsedField field, string fieldDir)
        {
            if (!Directory.Exists(fieldDir))
                Directory.CreateDirectory(fieldDir);

            File.WriteAllText(Path.Combine(fieldDir, "agshare.txt"), field.FieldId.ToString());
            FieldPlaneFiles.Save(fieldDir, DateTime.Now, field.Origin);
            BoundaryFiles.Save(fieldDir, field.Boundaries);
            TrackFiles.Save(fieldDir, field.Tracks);

            // The local data now mirrors the cloud copy, so any earlier sync baseline is stale. Drop it so the
            // next upload compares against the downloaded state instead of silently skipping deletions.
            AgShareSyncStore.Delete(fieldDir);

            // These files are local user data - only create if they don't exist yet
            if (!File.Exists(Path.Combine(fieldDir, "Flags.txt")))
                FlagsFiles.Save(fieldDir, new List<CFlag>());
            if (!File.Exists(Path.Combine(fieldDir, "Headland.txt")))
                HeadlandFiles.Save(fieldDir, new List<CBoundaryList>());
            if (!File.Exists(Path.Combine(fieldDir, "Contour.txt")))
                ContourFiles.CreateFile(fieldDir);
            // Sections.txt is always local - never created or overwritten by AgShare download
        }
    }

}
