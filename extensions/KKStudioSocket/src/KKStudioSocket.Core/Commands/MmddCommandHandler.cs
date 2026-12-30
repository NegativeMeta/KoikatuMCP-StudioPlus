using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;

namespace KKStudioSocket.Commands
{
    public class MmddCommandHandler : BaseCommandHandler
    {
        public MmddCommandHandler(Action<string> sendCallback) : base(sendCallback) { }

        private bool _completed;

        private void Complete(string json)
        {
            if (_completed) return;
            _completed = true;
            Send(json);
        }

        // VNGE checks its own three-second Animator deadline from the update job.
        // Release the dispatcher even if VNGE stops pumping jobs altogether.
        private IEnumerator WatchBridge()
        {
            var timer = Stopwatch.StartNew();
            while (!_completed && timer.ElapsedMilliseconds < 8000) yield return null;
            if (!_completed) Complete(Services.CommandDispatcher.Error("ANIMATION_TIMEOUT",
                "VNGE stopped responding. Inspect animation_control_status before retrying."));
        }

        // Compile once per capture/export. The delegate retains the paused director and checks its identity.
        internal static Action<double> PrepareSampler(double lastSecond)
        {
            var engine = Services.AnimationControlGuard.GetVngeEngine();
            if (engine == null) throw new CommandException("MMDD_NOT_INITIALIZED", "Open VNGE > Utilities > MMD Director first.");
            using (var stream = typeof(MmddCommandHandler).Assembly.GetManifestResourceStream("KKStudioSocket.mmdd_mcp_bridge.py"))
            using (var reader = new StreamReader(stream))
            {
                var scope = engine.CreateScope();
                scope.SetVariable("mmdd_request_json", JsonConvert.SerializeObject(new { command = "prepare_sample", lastSecond }));
                engine.CreateScriptSourceFromString(reader.ReadToEnd()).Execute(scope);
                var result = Newtonsoft.Json.Linq.JObject.Parse(scope.GetVariable<string>("mmdd_response_json"));
                if ((string)result["type"] != "success") throw new CommandException((string)result["code"], (string)result["message"]);
                return scope.GetVariable<Action<double>>("mmdd_sampler");
            }
        }

        public void Handle(string requestJson, string resource = "mmdd_mcp_bridge.py")
        {
            try
            {
                // Reuse VNGE's live IronPython engine; a separate engine cannot access its loaded game state.
                var engine = Services.AnimationControlGuard.GetVngeEngine();
                if (engine == null)
                {
                    Send(JsonConvert.SerializeObject(new { type = "error",
                        code = resource == "mmdd_mcp_bridge.py" ? "MMDD_NOT_INITIALIZED" : "VNGE_NOT_INITIALIZED",
                        message = "VNGE Unity.Console engine is unavailable. Open VNGE > Utilities > MMD Director for MMDD commands." }));
                    return;
                }
                using (var stream = typeof(MmddCommandHandler).Assembly.GetManifestResourceStream("KKStudioSocket." + resource))
                using (var reader = new StreamReader(stream))
                {
                    var scope = engine.CreateScope();
                    scope.SetVariable("mmdd_request_json", requestJson);
                    scope.SetVariable("animation_send_response", new Action<string>(Complete));
                    engine.CreateScriptSourceFromString(reader.ReadToEnd()).Execute(scope);
                    var response = scope.GetVariable<string>("mmdd_response_json");
                    if (response != null) Complete(response);
                    else KKStudioSocketPlugin.Instance.StartCoroutine(WatchBridge());
                }
            }
            catch (Exception ex)
            {
                Complete(JsonConvert.SerializeObject(new { type = "error", code = "BRIDGE_ERROR", message = ex.GetBaseException().Message }));
            }
        }
    }
}
