using System;

namespace TMG {
    /// <summary>
    /// <see cref="SteamWorkerRequest"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    [Serializable]
    public sealed class SteamWorkerRequest {
        public const int PROTOCOL_VERSION = 1;

        public int protocolVersion;
        public int requestId;
        public uint appId;
        public string steamId;
        public string command;
        public string fileName;
    }
}
