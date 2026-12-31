using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json.Linq;

namespace KKStudioSocket.Commands
{
    internal sealed class TemplateCommandHandler : BaseCommandHandler
    {
        private static readonly Dictionary<string, BatchOperation[]> Templates =
            new Dictionary<string, BatchOperation[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly Regex Symbol = new Regex(@"^\{\{([a-zA-Z_][a-zA-Z0-9_]*)\}\}\z");

        internal TemplateCommandHandler(Action<string> reply) : base(reply) { }
        private static CommandException Invalid(string reason) => new CommandException("INVALID_ARGUMENT", reason);

        private static IEnumerable<JValue> Values(JObject args) =>
            args == null ? Enumerable.Empty<JValue>() : args.Descendants().OfType<JValue>()
                .Where(v => v.Type == JTokenType.String && Symbol.IsMatch((string)v));

        private static string Key(JValue value) => Symbol.Match((string)value).Groups[1].Value;
        private static object Describe(string name, BatchOperation[] steps) => new {
            name, operations = steps.Select(s => s.tool).ToArray(),
            bindings = steps.SelectMany(s => Values(s.args)).Select(Key).Distinct().ToArray()
        };

        internal void Handle(TemplateCommand cmd, OperationRegistry operation)
        {
            if (cmd.command == "scene_template_list")
            {
                SendResult(Templates.Select(p => Describe(p.Key, p.Value)).ToArray());
                return;
            }
            if (cmd.command == "scene_template_save")
            {
                if (string.IsNullOrEmpty(cmd.name) || cmd.name.Trim().Length == 0 || cmd.name.Length > 80)
                    throw Invalid("Provide a template name of 1-80 characters.");
                if (Templates.ContainsKey(cmd.name)) throw Invalid("Template name already in use.");
                if (Templates.Count >= 100) throw Invalid("Session template limit reached.");
                if (cmd.operations == null || cmd.operations.Length < 1 || cmd.operations.Length > 100)
                    throw Invalid("Supply 1-100 operations.");
                foreach (var op in cmd.operations)
                    if (!BatchCatalog.Supports(op?.tool) || op.tool == "load_scene" || op.tool == "new_scene")
                        throw Invalid("Unsupported template step. Scene replacements require a separate call.");
                Templates.Add(cmd.name, cmd.operations);
                SendResult(Describe(cmd.name, cmd.operations));
                return;
            }
            if (cmd.command != "scene_template_apply") throw Invalid("Unknown template command.");
            if (!Templates.TryGetValue(cmd.template ?? "", out var steps))
                throw new CommandException("TEMPLATE_NOT_FOUND", "Choose a template from scene_template_list.");
            if (cmd.bindings == null) throw Invalid("Supply a bindings object.");
            var used = new HashSet<string>();
            var refs = new Dictionary<string, JObject>();
            var operations = new List<BatchOperation>();
            foreach (var step in steps)
            {
                var args = (JObject)step.args?.DeepClone();
                foreach (var placeholder in Values(args).ToArray())
                {
                    var key = Key(placeholder);
                    if (cmd.bindings[key] == null) throw Invalid("Missing binding: " + key);
                    placeholder.Replace(cmd.bindings[key].DeepClone());
                    used.Add(key);
                }
                var op = new BatchOperation { tool = step.tool, @ref = step.@ref, args = args };
                BatchCatalog.Build(op, refs, true, null);
                if (op.@ref != null) refs.Add(op.@ref, new JObject());
                operations.Add(op);
            }
            if (cmd.bindings.Properties().Any(p => !used.Contains(p.Name))) throw Invalid("Unexpected binding.");
            new BatchCommandHandler(Send).Handle(new BatchCommand { operations = operations.ToArray() }, operation);
        }
    }
}
