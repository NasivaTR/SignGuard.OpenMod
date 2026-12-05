using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace SignGuard.OpenMod.Services
{
    public static class AtomicFileHelper
    {
        public static T LoadJson<T>(string filePath, out bool isCorrupted, out string errorMessage) where T : class, new()
        {
            isCorrupted = false;
            errorMessage = string.Empty;

            if (!File.Exists(filePath))
                return new T();

            try
            {
                string json = File.ReadAllText(filePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                {
                    isCorrupted = true;
                    errorMessage = $"Data file '{filePath}' is empty or truncated; refusing to overwrite.";
                    return new T();
                }

                T? data = JsonConvert.DeserializeObject<T>(json);
                if (data == null)
                {
                    isCorrupted = true;
                    errorMessage = $"Data file '{filePath}' deserialized to null; refusing to overwrite.";
                    return new T();
                }

                return data;
            }
            catch (Exception ex)
            {
                isCorrupted = true;
                errorMessage = $"Data file '{filePath}' is corrupted ({ex.Message}); refusing to overwrite.";
                return new T();
            }
        }

        public static void SaveJsonAtomic<T>(string filePath, T data)
        {
            string? directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            string tempPath = filePath + ".tmp";
            string backupPath = filePath + ".bak";
            string json = JsonConvert.SerializeObject(data, Formatting.Indented);

            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                writer.Write(json);
                writer.Flush();
            }

            if (File.Exists(filePath))
            {
                File.Copy(filePath, backupPath, overwrite: true);
                File.Replace(tempPath, filePath, backupPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, filePath);
            }
        }
    }

    public sealed class AtomicJsonStore<T> : IDisposable where T : class, new()
    {
        private readonly string m_FilePath;
        private readonly Action<string> m_LogError;
        private readonly object m_Lock = new object();
        private readonly bool m_IsCorrupted;
        private Task m_SaveTask = Task.CompletedTask;
        private bool m_Disposed;

        public T Data { get; }

        public AtomicJsonStore(string filePath, Action<string> logError)
        {
            m_FilePath = filePath;
            m_LogError = logError;
            Data = AtomicFileHelper.LoadJson<T>(filePath, out m_IsCorrupted, out string error);
            if (m_IsCorrupted)
                m_LogError(error);
        }

        public void QueueSave(T snapshot)
        {
            lock (m_Lock)
            {
                if (m_Disposed || m_IsCorrupted)
                    return;

                m_SaveTask = m_SaveTask.ContinueWith(_ =>
                {
                    try
                    {
                        AtomicFileHelper.SaveJsonAtomic(m_FilePath, snapshot);
                    }
                    catch (Exception ex)
                    {
                        m_LogError($"Failed to save '{m_FilePath}': {ex.Message}");
                    }
                });
            }
        }

        public void Dispose()
        {
            Task pending;
            lock (m_Lock)
            {
                m_Disposed = true;
                pending = m_SaveTask;
            }

            try
            {
                pending.Wait(TimeSpan.FromSeconds(3));
            }
            catch
            {
            }
        }
    }
}
