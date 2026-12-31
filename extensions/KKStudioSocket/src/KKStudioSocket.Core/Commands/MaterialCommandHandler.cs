using System;
using System.IO;
using System.Linq;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json.Linq;
using Studio;
using UnityEngine;

namespace KKStudioSocket.Commands
{
    internal sealed class MaterialCommandHandler : SceneEditHandler
    {
        internal MaterialCommandHandler(Action<string> reply) : base(reply) { }

        private static float[] Rgba(Color c) => new[] { c.r, c.g, c.b, c.a };

        internal void Handle(MaterialCommand cmd) => Run(() =>
        {
            var obj = TransformResolver.Find(cmd.objectId);
            if (cmd.command == "item_material_set" || cmd.command == "item_properties_get")
                return Item(obj as OCIItem, cmd);
            // Match SceneController.GetObjectByID so the inspected tree equals the edited tree.
            var root = obj is OCIChar actor ? actor.charInfo.transform :
                obj is OCIItem item ? item.objectItem.transform : TransformResolver.Root(obj);
            var children = App.dicObjectCtrl.Values.Where(o => o != obj)
                .Select(o => o.guideObject?.transformTarget).Where(t => t != null && t.IsChildOf(root)).ToArray();
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var slots = (from renderer in renderers
                         where !children.Any(t => renderer.transform.IsChildOf(t))
                         from entry in renderer.sharedMaterials.Select((m, i) => new { m, i })
                         where entry.m != null
                         select new { renderer, entry.m, entry.i }).ToArray();
            if (cmd.command == "material_list")
                return slots.Select(s => new { renderer = s.renderer.name, material = Name(s.m),
                    index = s.i, shader = s.m.shader?.name }).ToArray();
            var matches = slots.Where(s => s.renderer.name == cmd.renderer && Name(s.m) == cmd.material).ToArray();
            if (matches.Length != 1) throw Invalid("Choose a unique renderer and material from material_list.");
            var slot = matches[0];
            var adapter = new MaterialEditorAdapter();
            var properties = adapter.Properties(slot.m);
            if (cmd.command == "material_properties")
                return new { cmd.objectId, cmd.renderer, cmd.material, shader = slot.m.shader.name,
                    loadedShaders = adapter.ShaderNames(),
                    properties = properties.Select(p => new { property = p.Key, type = p.Value,
                        value = Read(slot.m, "_" + p.Key, p.Value) }).ToArray() };
            if (!(obj is OCIItem) && !(obj is OCIChar)) throw Missing("MaterialEditor writes outside items and characters");
            // MaterialEditor selects by formatted name across the object, including child renderers.
            if (renderers.SelectMany(r => r.sharedMaterials).Count(m => m != null && Name(m) == cmd.material) != 1)
                throw Invalid("MaterialEditor requires a unique material name across this object hierarchy.");
            var id = obj.objectInfo.dicKey;
            if (cmd.command == "material_shader_set")
            {
                adapter.RequireShader(cmd.shader);
                Editing = true;
                adapter.Shader(id, slot.renderer.materials[slot.i], cmd.shader);
                if (slot.renderer.sharedMaterials[slot.i].shader.name != cmd.shader)
                    throw new CommandException("SHADER_REJECTED", "The requested shader was not applied.");
                return new { cmd.objectId, cmd.renderer, cmd.material, cmd.shader };
            }
            if (cmd.command != "material_set") throw Invalid("Unknown material command.");
            var property = (cmd.property ?? "").TrimStart('_');
            if (!properties.TryGetValue(property, out var kind))
                throw new CommandException("PROPERTY_NOT_FOUND", "Use a property from material_properties.");
            object value;
            if (kind == "Float" && (cmd.value is double || cmd.value is long || cmd.value is float || cmd.value is int))
            {
                var number = Convert.ToSingle(cmd.value);
                Range(number, "value", float.MinValue);
                value = number;
            }
            else if (kind == "Color" && cmd.value is JArray array &&
                array.All(v => v.Type == JTokenType.Float || v.Type == JTokenType.Integer))
                value = ColorValue(array.ToObject<float[]>(), slot.m.GetColor("_" + property));
            else if (kind == "Vector" && cmd.value is JArray vector && vector.Count == 4 &&
                vector.All(v => v.Type == JTokenType.Float || v.Type == JTokenType.Integer))
            {
                var data = vector.ToObject<float[]>();
                if (!data.All(TransformResolver.Finite)) throw Invalid("Supply a finite Vector4.");
                value = new Vector4(data[0], data[1], data[2], data[3]);
            }
            else throw Invalid("Supply a Float, RGB(A) Color or four-component Vector. Other types are read-only.");
            Editing = true;
            adapter.Set(id, slot.renderer.materials[slot.i], property, value);
            var applied = slot.renderer.sharedMaterials[slot.i];
            var key = "_" + property;
            if ((value is float scalar && !Mathf.Approximately(applied.GetFloat(key), scalar)) ||
                (value is Color color && applied.GetColor(key) != color) ||
                (value is Vector4 expected && applied.GetVector(key) != expected))
                throw new CommandException("MATERIAL_REJECTED", "MaterialEditor did not apply the requested property.");
            return new { cmd.objectId, cmd.renderer, cmd.material, property, value = Read(applied, key, kind) };
        });

        private static string Name(Material m) => m.name.Replace("(Instance)", "").Replace(" Instance", "").Trim();

        private static object Read(Material m, string key, string kind)
        {
            switch (kind)
            {
                case "Color": return Rgba(m.GetColor(key));
                case "Float": return m.GetFloat(key);
                case "Texture": return m.GetTexture(key)?.name;
                case "Vector":
                    var v = m.GetVector(key);
                    return new[] { v.x, v.y, v.z, v.w };
                default: return null;
            }
        }

        private object Item(OCIItem item, MaterialCommand cmd)
        {
            if (item == null) throw new CommandException("NOT_ITEM", "Expected a Studio item.");
            var info = item.itemInfo;
            if (cmd.command == "item_material_set")
            {
                if (cmd.emissionColor == null && !cmd.emissionPower.HasValue && cmd.lineColor == null &&
                    !cmd.lineWidth.HasValue && cmd.texturePath == null) throw Invalid("Supply at least one item channel.");
                if ((cmd.emissionColor != null && !item.checkEmissionColor) ||
                    (cmd.emissionPower.HasValue && !item.checkEmissionPower) ||
                    ((cmd.lineColor != null || cmd.lineWidth.HasValue) && !item.checkLine) ||
                    (cmd.texturePath != null && !item.checkPanel)) throw Missing("A selected item channel");
                Range(cmd.emissionPower, "emissionPower");
                Range(cmd.lineWidth, "lineWidth");
                var emission = ColorValue(cmd.emissionColor, info.emissionColor);
                var line = ColorValue(cmd.lineColor, info.lineColor);
                var dir = Path.GetFullPath(Path.Combine(UserData.Path, "bg"));
                var texture = cmd.texturePath == null ? null : UserFiles.Resolve(dir, cmd.texturePath).Substring(dir.Length + 1);
                Editing = true;
                if (cmd.emissionColor != null) item.SetEmissionColor(emission);
                if (cmd.emissionPower.HasValue) item.SetEmissionPower(cmd.emissionPower.Value);
                if (cmd.lineColor != null) item.SetLineColor(line);
                if (cmd.lineWidth.HasValue) item.SetLineWidth(cmd.lineWidth.Value);
                if (texture != null) item.SetMainTex(texture);
            }
            return new { cmd.objectId, colors = info.color?.Select(Rgba).ToArray(), info.alpha,
                emissionColor = Rgba(info.emissionColor), info.emissionPower, lineColor = Rgba(info.lineColor),
                info.lineWidth, texturePath = info.panel?.filePath, item.useColor, item.checkAlpha, item.checkLine,
                item.checkPanel, item.checkEmissionColor, item.checkEmissionPower };
        }
    }
}
