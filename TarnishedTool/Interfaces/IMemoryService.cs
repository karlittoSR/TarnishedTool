// 

using System.Diagnostics;

namespace TarnishedTool.Interfaces;

public interface IMemoryService
{
    public bool IsAttached { get; }
    public Process? TargetProcess { get; }
    public nint BaseAddress { get; }
    public int ModuleMemorySize { get; }
    
    string ReadString(nint addr, int maxLength = 32);
    byte[] ReadBytes(nint addr, int size);
    public nint FollowPointers(nint baseAddress, int[] offsets, bool readFinalPtr, bool derefBase = true);

    T[] ReadArray<T>(nint addr, int count) where T : unmanaged;
    T Read<T>(nint addr) where T : unmanaged;
    string HexDump(nint addr, int size);

    void Write<T>(nint addr, T value) where T : unmanaged;
    void Write(nint addr, bool value);
    void WriteString(nint addr, string value, int maxLength = 32);
    void WriteBytes(nint addr, byte[] val);

    void SetBitValue(nint addr, int flagMask, bool setValue);
    bool IsBitSet(nint addr, int flagMask);

    void RunThread(nint address, uint timeout = uint.MaxValue);

    // Starts a game thread without waiting for it. Returns its handle, or 0 on failure.
    nint StartThread(nint address);

    // Waits for a thread from StartThread to end, then closes its handle. True if it ended.
    bool JoinThread(nint threadHandle, uint timeoutMs);

    void AllocateAndExecute(byte[] shellcode);
    void AllocCodeCave();

    nint AllocateMem(uint size);
    void FreeMem(nint addr);

    void StartAutoAttach();
    void Detach();
}