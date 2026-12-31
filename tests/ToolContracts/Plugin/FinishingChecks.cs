using System;
using System.IO;
using System.Collections.Generic;
using KKStudioSocket;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json.Linq;

internal static class FinishingChecks
{
    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (CommandException ex) when (ex.Code == code) { return; }
        throw new Exception("Expected " + code);
    }

    internal static void Check(Dictionary<string, JObject> refs)
    {
        JObject Build(string tool, string args) => BatchCatalog.Build(new BatchOperation {
            tool = tool, args = JObject.Parse(args)
        }, refs, false, null);

        var replace = Build("character_replace", "{characterId:'$actor.objects.0.objectId',path:'name.png',preservePose:false}")
            .ToObject<CharacterCommand>();
        var physics = Build("physics_set", "{characterId:7,hair:false,bustRight:true}").ToObject<PhysicsCommand>();
        var item = Build("item_material_set", "{objectId:7,lineColor:[1,0,0,1],emissionPower:0}").ToObject<MaterialCommand>();
        var material = Build("material_set", "{objectId:7,renderer:'r',material:'m',property:'Color',value:[1,0,0,1]}");
        var add = Build("accessory_add", "{characterId:7,category:121,itemId:0,slot:20}").ToObject<AccessoryCommand>();
        if (replace.characterId != 7 || replace.preservePose != false || replace.preserveTransform != true ||
            replace.preserveAnimation != true || physics.hair != false || physics.bustRight != true || physics.skirt != null ||
            item.lineColor.Length != 4 || item.emissionPower != 0 || ((JArray)material["value"]).Count != 4 ||
            add.itemId != 0 || add.slot != 20 || (int)Build("list_character_cards", "{}")["limit"] != 50 ||
            (int)Build("physics_settle", "{characterIds:[7]}")["frames"] != 30 ||
            (int)Build("redo", "{}")["steps"] != 1 || !(bool)Build("import_scene", "{fileName:'a'}")["backupCurrent"] ||
            (bool)Build("constraint_update", "{constraintId:2,rotation:false}")["rotation"])
            throw new Exception("Finishing batch DTOs lost values.");
        Reject("INVALID_ARGUMENT", () => Build("physics_set", "{characterId:7,hair:1}"));
        Reject("INVALID_ARGUMENT", () => Build("item_material_set", "{objectId:7,lineColor:[1,0]}"));
        Reject("INVALID_ARGUMENT", () => Build("accessory_replace", "{characterId:7,slot:2,category:121}"));
        Reject("INVALID_ARGUMENT", () => Build("list_character_cards", "{limit:201}"));
        Reject("INVALID_ARGUMENT", () => Build("accessory_catalog", "{offset:-1}"));
        Reject("INVALID_ARGUMENT", () => Build("physics_settle", "{frames:0}"));
        Reject("INVALID_ARGUMENT", () => Build("physics_set", "{characterId:7}"));
        Reject("INVALID_ARGUMENT", () => Build("undo", "{steps:101}"));
        Reject("INVALID_ARGUMENT", () => Build("constraint_update", "{constraintId:2}"));
        Reject("INVALID_COMMAND", () => Build("scene_restore_checkpoint", "{}"));
        Catalog();
        Template();
        Console.WriteLine("Finishing routes, card cache, path checks, typed template bindings and reuse passed.");
    }

    private static void Catalog()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "catalog_" + Guid.NewGuid().ToString("N"));
        var dir = Directory.CreateDirectory(Path.Combine(root, "female", "set")).FullName;
        try
        {
            var file = Path.Combine(dir, "A.png");
            File.WriteAllBytes(file, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAAB"));
            File.WriteAllText(Path.Combine(root, "other.png"), "a");
            var cmd = new CharacterCommand { search = "SET/", sex = "female", limit = 1 };
            JObject List() => JObject.FromObject(CharacterCardCatalog.List(root, cmd));
            if ((int)List()["total"] != 1 || (int)JObject.FromObject(CharacterCardCatalog.Preview(file))["width"] != 1)
                throw new Exception("Card filters or PNG metadata failed.");
            File.AppendAllText(file, "edited");
            if ((int)List()["cards"][0]["sizeBytes"] != 30) throw new Exception("Stale card size.");
            File.WriteAllText(Path.Combine(dir, "B.png"), "b");
            Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow.AddMinutes(-5));
            cmd.offset = 1;
            if ((int)List()["total"] != 2 || (string)List()["cards"][0]["name"] != "B.png")
                throw new Exception("Nested cache invalidation or pagination failed.");
            Reject("INVALID_PATH", () => UserFiles.Resolve(root, "../outside.png"));
            Reject("INVALID_PATH", () => UserFiles.Resolve(root, "file.exe"));
            Reject("INVALID_CARD", () => CharacterCardCatalog.Preview(Path.Combine(dir, "B.png")));
            Reject("INVALID_ARGUMENT", () => UserFiles.Page(0, 201));
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Template()
    {
        JObject result = null;
        var handler = new TemplateCommandHandler(json => result = JObject.Parse(json));
        handler.Handle(new TemplateCommand {
            command = "scene_template_save", name = "move", operations = new[] {
                new BatchOperation { tool = "add_folder", @ref = "f", args = JObject.Parse("{name:'{{label}}'}") },
                new BatchOperation { tool = "update_transform",
                    args = JObject.Parse("{objectId:'$f.objectId', position:'{{position}}'}") }
            }
        }, null);
        void Apply(string bindings)
        {
            var op = new OperationRegistry("batch");
            try { handler.Handle(new TemplateCommand {
                command = "scene_template_apply", template = "move", bindings = JObject.Parse(bindings)
            }, op); }
            finally { op.Complete(true, null); }
        }
        Reject("INVALID_ARGUMENT", () => Apply("{label:'a'}"));
        Reject("INVALID_ARGUMENT", () => Apply("{label:'a',position:[1,2]}"));
        Apply("{label:'a',position:[10,0,0]}");
        if ((string)result["type"] != "success" || TransformResolver.Object.pos != 10) throw new Exception("Template apply failed.");
        Apply("{label:'b',position:[20,0,0]}");
        if (TransformResolver.Object.pos != 20) throw new Exception("Template mutated its own placeholders.");
    }
}
