using System;
using Cluedo;
using Photon.Pun;

namespace ClueTempoMod;

// Speed and AI takeover only work outside matches with other people. Three independent
// signs are checked; if the state cannot be read, both stay locked.
internal static class OnlineGuard
{
    // Why it is locked, or null if the mod may act.
    internal static string BlockReason()
    {
        try
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.OfflineMode) return "network room (Photon)";

            var app = AppController.s_Instance;
            if (app == null) return "game not ready yet";

            var multiplayer = app.m_Multiplayer;
            if (multiplayer != null && !multiplayer.m_Local)
            {
                var controller = multiplayer.m_MultiplayerController;
                if (controller != null && controller.IsInRoom()) return "multiplayer room";
            }

            var game = app.m_GameController?.m_GameContext?.GameData;
            if (game != null && game.IsOnlineGame) return "online match";

            return null;
        }
        catch (Exception error)
        {
            return $"online status unreadable ({error.GetType().Name})";
        }
    }
}
