using System;
using System.Threading.Tasks;
using MusicRpc.Models;
namespace MusicRpc.Players.Interfaces;
internal interface IMusicPlayer : IDisposable
{
    Task<PlayerInfo?> GetPlayerInfoAsync();
}