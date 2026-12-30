using System;
using Newtonsoft.Json;

namespace KKStudioSocket.Commands
{
    internal sealed class CommandException : Exception
    {
        public readonly string Code;

        public CommandException(string code, string message) : base(message)
        {
            Code = code;
        }
    }

    public abstract class BaseCommandHandler
    {
        protected Action<string> SendCallback { get; set; }
        
        public BaseCommandHandler(Action<string> sendCallback)
        {
            SendCallback = sendCallback;
        }
        
        protected void Send(string data)
        {
            SendCallback?.Invoke(data);
        }
        
        protected void SendResult(object data)
        {
            Send(JsonConvert.SerializeObject(new { type = "success", data }));
        }

        protected void SendFailure(Exception ex)
        {
            var error = ex as CommandException;
            if (error == null) KKStudioSocketPlugin.Logger.LogError(ex);
            Send(JsonConvert.SerializeObject(new
            {
                type = "error",
                code = error?.Code ?? "COMMAND_FAILED",
                message = ex.Message
            }));
        }

        protected void EnqueueAction(System.Action action)
        {
            KKStudioSocketPlugin.EnqueueMainThreadAction(action);
        }
    }
}