using System;
using System.Globalization;
using System.Linq;
using System.Text;
using FM.UI;
using SI.Bindable;
using SI.Core;
using SI.Interop;
using static TreinoVaz.Dados;

namespace TreinoVaz;

/// v1.11.0: abre a ficha de um jogador da lista. Envia ao jogo o mesmo evento de quando o usuário clica num nome.
/// Só navega: não mexe no jogador nem no save.
internal static class Ficha
{
    const uint CampoPessoa = 1685218662u;

    /// `id` = número interno da pessoa. Antes de abrir lê o nome no jogo: se não for o esperado, não abre nada.
    public static void Abrir(long id, string nome, Action<string> fim)
    {
        if (id <= 0) { fim("a lista é antiga: clica em \"Atualizar sugestoes\""); return; }
        TypedValue pessoa;
        try
        {
            var ids = new Il2CppSystem.Collections.Generic.List<InteropReference.Pair>();
            ids.Add(new InteropReference.Pair(CampoPessoa, (int)id));
            pessoa = TypedValue.Create<PersonReference>(new PersonReference(ids));
        }
        catch (Exception e) { Plugin.Log.LogError("[Treino] ficha: " + e); fim("o jogo não aceitou o pedido"); return; }
        string q = NovoEscopo();
        Segurar(q + ".p", pessoa);
        LerTodos(new[] { q + ".p.Name" }, v =>
        {
            string lido = LimparNome(Texto(Pegar(v, q + ".p.Name")));
            if (string.IsNullOrWhiteSpace(lido)) { fim("o jogo não respondeu com o nome dele"); return; }
            if (!MesmoNome(lido, nome)) { Plugin.Log.LogWarning($"[Treino] ficha: esperava {nome}, o jogo diz {lido}"); fim($"o número já é de outro jogador ({lido}): clica em \"Atualizar sugestoes\""); return; }
            try
            {
                var ev = EventBase<EmbeddedDataClickedEvent>.GetPooled();
                ev.Record = EmbeddedDataClickedEvent.PackValueInRecordForEvent(pessoa);
                GameSubsystems.Get<EventSubsystem>().SendEvent(ev);
                Plugin.Log.LogInfo($"[Treino] ficha: pedi ao jogo para abrir {lido}");
                fim(null);
            }
            catch (Exception e) { Plugin.Log.LogError("[Treino] ficha: " + e); fim("o jogo não abriu a ficha"); }
        });
    }

    static string[] Partes(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
        .ToLowerInvariant().Split(new[] { ' ', '-', '.', '\'' }, StringSplitOptions.RemoveEmptyEntries);

    /// O jogo pode mostrar a alcunha ou o nome curto: basta uma palavra em comum (3+ letras, ou o nome todo).
    static bool MesmoNome(string a, string b)
    {
        var x = Partes(a); var y = Partes(b);
        return x.SequenceEqual(y) || x.Where(p => p.Length >= 3).Intersect(y).Any();
    }
}
