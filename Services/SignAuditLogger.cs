using System;
using System.Collections.Generic;
using SignGuard.OpenMod.Models;

namespace SignGuard.OpenMod.Services
{
    public sealed class SignAuditLogger : IDisposable
    {
        private readonly object m_Lock = new object();
        private readonly AtomicJsonStore<List<SignLogEntry>> m_Store;

        public SignAuditLogger(string filePath, Action<string> logError)
        {
            m_Store = new AtomicJsonStore<List<SignLogEntry>>(filePath, logError);
        }

        public void Enqueue(SignLogEntry entry)
        {
            if (entry == null)
                return;

            lock (m_Lock)
            {
                m_Store.Data.Add(entry);
                m_Store.QueueSave(new List<SignLogEntry>(m_Store.Data));
            }
        }

        public void Dispose() => m_Store.Dispose();
    }
}
