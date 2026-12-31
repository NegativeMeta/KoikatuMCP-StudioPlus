using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using KKStudioSocket.Commands;
using UnityEngine;

namespace KKStudioSocket.Integrations
{
    // The Studio controller records overrides for extended scene save and invokes MaterialAPI.
    internal sealed class MaterialEditorAdapter
    {
        private readonly object controller;
        private readonly IDictionary properties, shaders;
        private readonly MethodInfo setFloat, setColor, setVector, setShader;

        private static CommandException Missing() => new CommandException("CAPABILITY_UNAVAILABLE",
            "KK_MaterialEditor with MaterialEditorAPI and a compatible Studio scene controller is required.");

        internal MaterialEditorAdapter()
        {
            var assembly = Chainloader.PluginInfos.Values.Where(p => p.Instance != null)
                .Select(p => p.Instance.GetType().Assembly)
                .FirstOrDefault(a => a.GetType("MaterialEditorAPI.MaterialAPI") != null);
            var api = assembly?.GetType("MaterialEditorAPI.MaterialEditorPluginBase");
            var studio = assembly?.GetType("KK_Plugins.MaterialEditor.MEStudio");
            controller = studio?.GetMethod("GetSceneController", BindingFlags.Public | BindingFlags.Static,
                null, Type.EmptyTypes, null)?.Invoke(null, null);
            properties = api?.GetField("XMLShaderProperties")?.GetValue(null) as IDictionary;
            shaders = api?.GetField("LoadedShaders")?.GetValue(null) as IDictionary;
            if (controller == null || properties == null || shaders == null) throw Missing();
            var type = controller.GetType();
            setShader = type.GetMethod("SetMaterialShader", new[] { typeof(int), typeof(Material), typeof(string), typeof(bool) });
            setFloat = Setter(type, "Float", typeof(float));
            setColor = Setter(type, "Color", typeof(Color));
            setVector = Setter(type, "Vector", typeof(Vector4));
            if (setFloat == null || setColor == null || setShader == null) throw Missing();
        }

        private static MethodInfo Setter(Type owner, string name, Type value) =>
            owner.GetMethod("SetMaterial" + name + "Property",
                new[] { typeof(int), typeof(Material), typeof(string), value, typeof(bool) });

        internal static bool Available()
        {
            try { new MaterialEditorAdapter(); return true; }
            catch { return false; }
        }

        internal Dictionary<string, string> Properties(Material material)
        {
            var result = new Dictionary<string, string>();
            var shader = material.shader.name;
            foreach (var key in new[] { "default", shader })
            {
                if (!(properties[key] is IDictionary entries)) continue;
                foreach (DictionaryEntry entry in entries)
                {
                    var name = entry.Key.ToString().TrimStart('_');
                    var kind = entry.Value.GetType().GetField("Type")?.GetValue(entry.Value)?.ToString();
                    if (kind != null && material.HasProperty("_" + name)) result[name] = kind;
                }
            }
            return result;
        }

        internal void Set(int id, Material material, string property, object value)
        {
            var method = value is Color ? setColor : value is Vector4 ? setVector : setFloat;
            if (method == null) throw Missing();
            method.Invoke(controller, new[] { (object)id, material, property, value, true });
        }

        internal string[] ShaderNames() => shaders.Keys.Cast<string>().OrderBy(n => n).ToArray();

        internal void RequireShader(string shader)
        {
            if (string.IsNullOrEmpty(shader) || !shaders.Contains(shader))
                throw new CommandException("SHADER_NOT_FOUND", "Choose a loaded MaterialEditor shader.");
        }

        internal void Shader(int id, Material material, string shader)
        {
            setShader.Invoke(controller, new object[] { id, material, shader, true });
        }
    }
}
