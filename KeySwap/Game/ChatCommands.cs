using System;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace KeySwap.Game;

/// <summary>Enters a command as if it had been typed into the chat box.</summary>
internal static unsafe class ChatCommands
{
    public static void Execute(string command)
    {
        var module = UIModule.Instance();
        if (module == null) throw new InvalidOperationException("The game is not ready.");

        var message = Utf8String.FromString(command);
        try
        {
            // Refuse characters the chat box itself would not accept, rather than send them.
            var length = message->StringLength;
            message->SanitizeString((AllowedEntities)0x27F, null);
            if (message->StringLength != length)
                throw new InvalidOperationException("It contains characters the chat box does not accept.");

            module->ProcessChatBoxEntry(message, IntPtr.Zero, false);
        }
        finally
        {
            message->Dtor(true);
        }
    }
}
