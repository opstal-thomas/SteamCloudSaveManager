using System;

namespace TMG {
    /// <summary>
    /// <see cref="SteamWorkerResponse"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    [Serializable]
    public sealed class SteamWorkerResponse {
        public int protocolVersion;
        public int requestId;
        public uint appId;
        public string steamId;
        public bool success;
        public bool fatal;
        public string error;
        public string[] files;
    }
}
