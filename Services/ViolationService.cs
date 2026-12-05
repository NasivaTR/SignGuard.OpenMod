using System;
using System.Collections.Generic;

namespace SignGuard.OpenMod.Services
{
    public sealed class ViolationService : IDisposable
    {
        private readonly object m_Lock = new object();
        private readonly AtomicJsonStore<Dictionary<string, int>> m_Store;

        public ViolationService(string filePath, Action<string> logError)
        {
            m_Store = new AtomicJsonStore<Dictionary<string, int>>(filePath, logError);
        }

        public int RecordViolation(string steamId)
        {
            if (string.IsNullOrEmpty(steamId))
                return 0;

            lock (m_Lock)
            {
                m_Store.Data.TryGetValue(steamId, out int current);
                int newCount = current + 1;
                m_Store.Data[steamId] = newCount;
                m_Store.QueueSave(new Dictionary<string, int>(m_Store.Data));
                return newCount;
            }
        }

        public void ResetViolations(string steamId)
        {
            if (string.IsNullOrEmpty(steamId))
                return;

            lock (m_Lock)
            {
                if (m_Store.Data.Remove(steamId))
                    m_Store.QueueSave(new Dictionary<string, int>(m_Store.Data));
            }
        }

        public void Dispose() => m_Store.Dispose();
    }
}
