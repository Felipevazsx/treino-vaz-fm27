using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TreinoVaz;

/// v1.10.1: o FM27 só usa o Input System novo do Unity; o Input antigo e os cliques do IMGUI não recebem nada.
/// Aqui leio a tecla e o rato diretamente e decido eu se um botão foi clicado.
internal static class Entrada
{
    public static bool F8 { get; private set; }
    public static Vector2 Rato { get; private set; } = new Vector2(-1, -1);   // coordenadas do IMGUI
    static Vector2? clique;      // clique por tratar, em coordenadas do IMGUI (y para baixo)
    static int quadroDoClique;
    static float ultimo = -10f;

    public static void Atualizar()
    {
        var k = Keyboard.current;
        F8 = k != null && k.f8Key.wasPressedThisFrame;
        var m = Mouse.current;
        if (m == null) return;
        var p = m.position.ReadValue();
        Rato = new Vector2(p.x, Screen.height - p.y);
        if (!m.leftButton.wasPressedThisFrame) return;
        clique = Rato;
        quadroDoClique = Time.frameCount;
    }

    /// Desenha o botão e devolve true uma única vez por clique, venha ele do Input System ou do próprio GUI.Button.
    public static bool Botao(Rect r, string texto)
    {
        bool nativo = GUI.Button(r, texto);
        float t = Time.unscaledTime;
        // o mesmo clique pode chegar pelos dois caminhos (ao carregar e ao largar): só conta o primeiro
        if (nativo && t - ultimo > 0.6f) { ultimo = t; clique = null; Plugin.Log.LogInfo($"[Treino] botão (jogo): {texto}"); return true; }
        if (Event.current == null || Event.current.type != EventType.Repaint) return false;
        if (!GUI.enabled || clique == null || !r.Contains(clique.Value)) return false;
        clique = null;
        if (t - ultimo < 0.15f) return false;
        ultimo = t;
        Plugin.Log.LogInfo($"[Treino] botão: {texto}");
        return true;
    }

    /// Um clique que não caiu em nenhum botão não pode ficar guardado para o próximo painel que abrir.
    public static void FimDoQuadro() { if (clique != null && Time.frameCount >= quadroDoClique) clique = null; }

    // ---------- escudo: impede que o clique no painel chegue também ao ecrã do jogo que está por baixo ----------
    static readonly List<VisualElement> escudos = new();
    static Rect atual;

    public static void Escudo(Rect r)
    {
        if (r == atual) return;
        atual = r;
        foreach (var e in escudos) { try { e.RemoveFromHierarchy(); } catch { } }      // sem aviso: o ecrã já fechou
        escudos.Clear();
        if (r.width <= 0) return;
        var vistos = new HashSet<IntPtr>();
        foreach (var o in UnityEngine.Object.FindObjectsByType(Il2CppInterop.Runtime.Il2CppType.Of<UIDocument>(), FindObjectsSortMode.None))
        {
            var raiz = o.TryCast<UIDocument>()?.rootVisualElement?.panel?.visualTree;
            if (raiz == null || !vistos.Add(raiz.Pointer)) continue;
            float larg = raiz.layout.width, alt = raiz.layout.height;
            if (!(larg > 1) || !(alt > 1)) continue;
            float ex = larg / Screen.width, ey = alt / Screen.height;
            var e = new VisualElement { name = "TreinoVazEscudo", pickingMode = PickingMode.Position };
            e.style.position = Position.Absolute;
            e.style.left = r.x * ex; e.style.top = r.y * ey;
            e.style.width = r.width * ex; e.style.height = r.height * ey;
            raiz.Add(e); e.BringToFront();
            escudos.Add(e);
        }
        if (r.height > 100) Plugin.Log.LogInfo($"[Treino] escudo em {escudos.Count} painel(is) do jogo");
    }
}
