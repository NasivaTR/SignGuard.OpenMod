namespace SignGuard.OpenMod.Services
{
    /// <summary>
    /// Fills the placeholders of the punishment command. The character name is chosen by the player,
    /// so it must not be able to add arguments or point the command at somebody else.
    /// </summary>
    public static class PunishmentCommandBuilder
    {
        public static string Build(string template, string playerName, string steamId, int count)
        {
            // Odd segments are inside quotes, where spaces cannot split an argument.
            string[] segments = template.Replace("{steamid}", steamId).Replace("{count}", count.ToString()).Split('"');
            for (int i = 0; i < segments.Length; i++)
                segments[i] = segments[i].Replace("{player}", IsSafe(playerName, i % 2 == 1) ? playerName : steamId);

            return string.Join("\"", segments);
        }

        private static bool IsSafe(string name, bool quoted)
        {
            if (string.IsNullOrWhiteSpace(name) || name.IndexOf('"') >= 0 || name.IndexOf('/') >= 0)
                return false;

            // A name that looks like a Steam ID would target that account instead.
            if (ulong.TryParse(name, out _))
                return false;

            if (quoted)
                return true;

            foreach (char ch in name)
            {
                if (char.IsWhiteSpace(ch))
                    return false;
            }

            return true;
        }
    }
}
