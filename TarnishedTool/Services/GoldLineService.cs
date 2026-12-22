using System;
using System.Collections.Generic;
using System.Numerics;
using TarnishedTool.Enums;
using TarnishedTool.Interfaces;
using TarnishedTool.Memory;
using TarnishedTool.Utilities;
using static TarnishedTool.Memory.Offsets;

namespace TarnishedTool.Services;

// Runs a small thread inside the game (asm resource GoldLineDraw). Each time CSEzDraw
// switches command buffers, which happens once per game frame, the thread sets the line
// color and re-issues CSEzDraw::draw_line for every visible segment. The tool only writes
// the vertices and how many of them are visible.
public class GoldLineService(IMemoryService memoryService) : IGoldLineService
{
    // Memory block layout, shared with the GoldLineDraw asm.
    private const int StopFlag = 0x00;
    private const int VertexCount = 0x04;
    private const int HeadEnabled = 0x0C;
    private const int RendManGlobal = 0x10;
    private const int DrawLine = 0x18;
    private const int CreateWaitableTimerExW = 0x20;
    private const int SetWaitableTimer = 0x28;
    private const int WaitForSingleObject = 0x30;
    private const int CloseHandle = 0x38;
    private const int DueTime = 0x40;
    private const int LineColor = 0x50;
    private const int Head = 0x60;
    private const int FramesToLive = 0x70;
    private const int Code = 0x100;
    private const int Vertices = 0x1000;

    private const int VertexCapacity = 4096;
    private const uint BlockSize = Vertices + VertexCapacity * 16;

    // The thread checks for a new frame every 0.5 ms (relative due time, 100 ns units).
    private const long PollInterval = -5000;

    // Without a refresh from the tool, the line disappears after this many frames.
    private const int FramesWithoutRefresh = 30;

    private static readonly float[] Gold = [1.0f, 0.78f, 0.1f, 1.0f];

    private nint _block;
    private nint _thread;
    private int _vertexCount;
    private bool _visible;

    public bool IsSupported => EzDraw.RendMan != 0 && EzDraw.DrawLine != 0;
    public int MaxVertices => VertexCapacity;
    public bool IsRunning => _block != IntPtr.Zero;

    public void SetVertices(IReadOnlyList<Vector4> vertices)
    {
        if (!EnsureStarted()) return;

        int count = Math.Min(vertices.Count, VertexCapacity);
        var bytes = new byte[count * 16];
        for (int i = 0; i < count; i++)
        {
            var v = vertices[i];
            Buffer.BlockCopy(BitConverter.GetBytes(v.X), 0, bytes, i * 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(v.Y), 0, bytes, i * 16 + 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(v.Z), 0, bytes, i * 16 + 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(v.W), 0, bytes, i * 16 + 12, 4);
        }

        // Hide while the vertices change so the thread never draws a half-written list.
        memoryService.Write(_block + VertexCount, 0);
        if (count > 0) memoryService.WriteBytes(_block + Vertices, bytes);
        _vertexCount = count;
        _visible = false;
    }

    public void SetProgress(int vertexCount, Vector3? head)
    {
        if (_block == IntPtr.Zero) return;

        vertexCount = Math.Max(0, Math.Min(vertexCount, _vertexCount));
        if (head.HasValue && vertexCount > 0)
        {
            var h = head.Value;
            var bytes = new byte[16];
            Buffer.BlockCopy(BitConverter.GetBytes(h.X), 0, bytes, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(h.Y), 0, bytes, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(h.Z), 0, bytes, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(1f), 0, bytes, 12, 4);
            memoryService.WriteBytes(_block + Head, bytes);
            memoryService.Write(_block + HeadEnabled, 1);
        }
        else
        {
            memoryService.Write(_block + HeadEnabled, 0);
        }

        memoryService.Write(_block + VertexCount, vertexCount);
        memoryService.Write(_block + FramesToLive, FramesWithoutRefresh);
        _visible = vertexCount > 0;
    }

    public void Hide()
    {
        if (_block == IntPtr.Zero || !_visible) return;
        memoryService.Write(_block + VertexCount, 0);
        memoryService.Write(_block + HeadEnabled, 0);
        _visible = false;
    }

    public void Stop()
    {
        if (_block == IntPtr.Zero) return;
        try
        {
            memoryService.Write(_block + StopFlag, 1);
            // Free the code only once the thread has left it.
            if (memoryService.JoinThread(_thread, 1000))
                memoryService.FreeMem(_block);
        }
        catch { }
        _block = IntPtr.Zero;
        _thread = IntPtr.Zero;
        _vertexCount = 0;
        _visible = false;
    }

    public void Forget()
    {
        try { memoryService.JoinThread(_thread, 0); } catch { }
        _block = IntPtr.Zero;
        _thread = IntPtr.Zero;
        _vertexCount = 0;
        _visible = false;
    }

    private bool EnsureStarted()
    {
        if (_block != IntPtr.Zero) return true;
        if (!IsSupported || !memoryService.IsAttached) return false;

        nint kernel32 = Kernel32.GetModuleHandle("kernel32.dll");
        nint createTimer = Kernel32.GetProcAddress(kernel32, "CreateWaitableTimerExW");
        nint setTimer = Kernel32.GetProcAddress(kernel32, "SetWaitableTimer");
        nint wait = Kernel32.GetProcAddress(kernel32, "WaitForSingleObject");
        nint closeHandle = Kernel32.GetProcAddress(kernel32, "CloseHandle");
        if (createTimer == IntPtr.Zero || setTimer == IntPtr.Zero || wait == IntPtr.Zero ||
            closeHandle == IntPtr.Zero)
            return false;

        nint block = memoryService.AllocateMem(BlockSize);
        if (block == IntPtr.Zero) return false;

        // System DLLs load at the same address in every process of a session, so the
        // tool's own kernel32 addresses are valid inside the game.
        var header = new byte[Code];
        BitConverter.GetBytes((long)EzDraw.RendMan).CopyTo(header, RendManGlobal);
        BitConverter.GetBytes((long)EzDraw.DrawLine).CopyTo(header, DrawLine);
        BitConverter.GetBytes((long)createTimer).CopyTo(header, CreateWaitableTimerExW);
        BitConverter.GetBytes((long)setTimer).CopyTo(header, SetWaitableTimer);
        BitConverter.GetBytes((long)wait).CopyTo(header, WaitForSingleObject);
        BitConverter.GetBytes((long)closeHandle).CopyTo(header, CloseHandle);
        BitConverter.GetBytes(PollInterval).CopyTo(header, DueTime);
        for (int i = 0; i < 4; i++)
            BitConverter.GetBytes(Gold[i]).CopyTo(header, LineColor + i * 4);

        memoryService.WriteBytes(block, header);
        memoryService.WriteBytes(block + Code, AsmLoader.GetAsmBytes(AsmScript.GoldLineDraw));

        nint thread = memoryService.StartThread(block + Code);
        if (thread == IntPtr.Zero)
        {
            memoryService.FreeMem(block);
            return false;
        }

        _block = block;
        _thread = thread;
        return true;
    }
}
