using System.Collections.Generic;
using System.Numerics;

namespace TarnishedTool.Interfaces;

// Draws one polyline in the game world with the game's own debug line renderer.
// Positions are in the player's physics (havok) space; W = 0 marks a vertex that
// must not be connected (it belongs to another map).
public interface IGoldLineService
{
    // The renderer was found in this game version.
    bool IsSupported { get; }

    int MaxVertices { get; }

    // The drawing thread is running; false after Stop or Forget, until SetVertices.
    bool IsRunning { get; }

    // Replaces the polyline. Draws nothing until SetProgress.
    void SetVertices(IReadOnlyList<Vector4> vertices);

    // Draws the first vertexCount vertices, plus a segment from the last of them to
    // head when it is given. Must be called at least every few frames: the line
    // disappears on its own about half a second after the last call.
    void SetProgress(int vertexCount, Vector3? head);

    void Hide();

    // Ends the drawing thread and frees its memory (tool closing).
    void Stop();

    // The game process is gone: drop the thread and memory without touching them.
    void Forget();
}
