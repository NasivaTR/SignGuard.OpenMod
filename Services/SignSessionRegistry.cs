using System;
using System.Collections.Generic;
using SDG.Unturned;
using SignGuard.OpenMod.Models;

namespace SignGuard.OpenMod.Services
{
    public sealed class SignSessionRegistry : IDisposable
    {
        public const int MaxTrackedSigns = 50;

        private readonly object m_Lock = new object();
        private readonly AtomicJsonStore<SignRegistryData> m_Store;
        private readonly Dictionary<uint, TrackedSignInfo> m_ByInstanceId = new Dictionary<uint, TrackedSignInfo>();
        private readonly Dictionary<int, TrackedSignInfo> m_BySessionId = new Dictionary<int, TrackedSignInfo>();

        public SignSessionRegistry(string filePath, Action<string> logError)
        {
            m_Store = new AtomicJsonStore<SignRegistryData>(filePath, logError);
            SignRegistryData data = m_Store.Data;
            data.Signs ??= new List<TrackedSignInfo>();
            if (data.NextId < 1)
                data.NextId = 1;

            if (data.Signs.Count > MaxTrackedSigns)
                data.Signs.RemoveRange(0, data.Signs.Count - MaxTrackedSigns);

            foreach (TrackedSignInfo info in data.Signs)
            {
                if (info == null) continue;
                m_ByInstanceId[info.InstanceId] = info;
                m_BySessionId[info.SessionId] = info;
                if (info.SessionId >= data.NextId)
                    data.NextId = info.SessionId + 1;
            }
        }

        public TrackedSignInfo RegisterOrUpdate(
            uint instanceId,
            float x,
            float y,
            float z,
            ulong ownerSteamId,
            string editorName,
            ulong editorSteamId,
            InteractableSign? sign = null)
        {
            lock (m_Lock)
            {
                SignRegistryData data = m_Store.Data;
                if (m_ByInstanceId.TryGetValue(instanceId, out TrackedSignInfo? info))
                {
                    data.Signs.Remove(info);
                }
                else
                {
                    info = new TrackedSignInfo
                    {
                        SessionId = data.NextId++,
                        InstanceId = instanceId
                    };
                    m_ByInstanceId[instanceId] = info;
                    m_BySessionId[info.SessionId] = info;
                }

                info.X = x;
                info.Y = y;
                info.Z = z;
                info.OwnerSteamId = ownerSteamId;
                info.LastEditorName = editorName ?? string.Empty;
                info.LastEditorSteamId = editorSteamId;
                info.UpdatedAtUtc = DateTime.UtcNow;
                if (sign != null)
                    info.SignRef = new WeakReference<InteractableSign>(sign);

                data.Signs.Add(info);

                while (data.Signs.Count > MaxTrackedSigns)
                {
                    TrackedSignInfo oldest = data.Signs[0];
                    data.Signs.RemoveAt(0);
                    m_BySessionId.Remove(oldest.SessionId);
                    m_ByInstanceId.Remove(oldest.InstanceId);
                }

                m_Store.QueueSave(new SignRegistryData
                {
                    NextId = data.NextId,
                    Signs = new List<TrackedSignInfo>(data.Signs)
                });

                return info;
            }
        }

        public bool TryGetBySessionId(int sessionId, out TrackedSignInfo? info)
        {
            lock (m_Lock)
            {
                return m_BySessionId.TryGetValue(sessionId, out info);
            }
        }

        public void Dispose() => m_Store.Dispose();
    }
}
