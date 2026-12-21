using System;
using System.Numerics;
using TarnishedTool.Enums;
using TarnishedTool.Interfaces;
using TarnishedTool.Memory;
using TarnishedTool.Models;
using TarnishedTool.Utilities;
using static TarnishedTool.Memory.Offsets;

namespace TarnishedTool.Services
{
    public class TargetService(
        IMemoryService memoryService,
        HookManager hookManager,
        IPlayerService playerService,
        IReminderService reminderService,
        IChrInsService chrInsService)
        : ITargetService
    {
        public void ToggleTargetHook(bool isEnabled)
        {
            var code = CodeCaveOffsets.Base + CodeCaveOffsets.SaveTargetPtrCode;
            if (isEnabled)
            {
                reminderService.TrySetReminder();
                var hook = Hooks.LockedTargetPtr;
                var savedPtr = CodeCaveOffsets.Base + CodeCaveOffsets.TargetPtr;
                var bytes = AsmLoader.GetAsmBytes(AsmScript.LockedTarget);
                AsmHelper.WriteRelativeOffsets(bytes, [
                    (code + 0x7, savedPtr, 7, 0x7 + 3),
                    (code + 0xE, hook + 0x7, 5, 0xE + 1)
                ]);
                memoryService.WriteBytes(code, bytes);
                hookManager.InstallHook(code, hook,
                    [0x48, 0x8B, 0x8F, 0x88, 0x00, 0x00, 0x00]);
            }
            else
            {
                hookManager.UninstallHook(code);
            }
        }

        public nint GetTargetChrIns() =>
            memoryService.Read<nint>(CodeCaveOffsets.Base + CodeCaveOffsets.TargetPtr);

        // The slot the lock-on hook fills. Writing it re-targets every target feature at once.
        public void SetTargetChrIns(nint chrIns)
        {
            if (CodeCaveOffsets.Base == IntPtr.Zero) return;
            memoryService.Write(CodeCaveOffsets.Base + CodeCaveOffsets.TargetPtr, chrIns);
        }

        public void SetHp(int health) => chrInsService.SetHp(GetTargetChrIns(), health);
        public int GetCurrentHp() => chrInsService.GetCurrentHp(GetTargetChrIns());
        public int GetMaxHp() => chrInsService.GetMaxHp(GetTargetChrIns());
        public float GetCurrentPoise() => chrInsService.GetCurrentPoise(GetTargetChrIns());
        public float GetMaxPoise() => chrInsService.GetMaxPoise(GetTargetChrIns());
        public float GetPoiseTimer() => chrInsService.GetPoiseTimer(GetTargetChrIns());
        public Vector3 GetLocalCoords() => chrInsService.GetLocalCoords(GetTargetChrIns());
        public float GetSpeed() => chrInsService.GetSpeed(GetTargetChrIns());
        public void SetSpeed(float speed) => chrInsService.SetSpeed(GetTargetChrIns(), speed);

        public void ToggleTargetAi(bool isDisableTargetAiEnabled) =>
            chrInsService.ToggleTargetAi(GetTargetChrIns(), isDisableTargetAiEnabled);

        public bool IsAiDisabled() => chrInsService.IsAiDisabled(GetTargetChrIns());

        public void ToggleNoAttack(bool isNoAttackEnabled) =>
            chrInsService.ToggleNoAttack(GetTargetChrIns(), isNoAttackEnabled);

        public bool IsNoAttackEnabled() => chrInsService.IsNoAttackEnabled(GetTargetChrIns());

        public void ToggleNoMove(bool isNoMoveEnabled) =>
            chrInsService.ToggleNoMove(GetTargetChrIns(), isNoMoveEnabled);

        public bool IsNoMoveEnabled() => chrInsService.IsNoMoveEnabled(GetTargetChrIns());

        public void ForceAct(int act) =>
            memoryService.Write(GetAiThinkPtr() + ChrIns.AiThinkOffsets.ForceAct, (byte)act);

        public int GetLastAct() =>
            memoryService.Read<byte>(GetAiThinkPtr() + ChrIns.AiThinkOffsets.LastAct);

        public int GetForceAct() =>
            memoryService.Read<byte>(GetAiThinkPtr() + ChrIns.AiThinkOffsets.ForceAct);

        public void ToggleRepeatAct(bool isRepeatActEnabled)
        {
            hookManager.UninstallHook(CodeCaveOffsets.Base + CodeCaveOffsets.ForceActSequence);
            IntPtr instruction = GetForceActInstructionAddress();
            byte[] bytes = OriginalBytesByPatch.GetForceActIdx.GetOriginal();
            bytes[3] = isRepeatActEnabled ? GetLastActOffsetByte() : GetForceActOffsetByte();
            memoryService.WriteBytes(instruction, bytes);
        }

        public bool IsTargetRepeating()
        {
            IntPtr instruction = GetForceActInstructionAddress();
            byte actual = memoryService.Read<byte>(GetRepeatActPatchAddress(instruction));
            return actual == GetLastActOffsetByte();
        }

        private IntPtr GetForceActInstructionAddress()
        {
            IntPtr hook = (IntPtr)Hooks.GetForceActIdx;
            byte[] bytes = memoryService.ReadBytes(hook, 11);

            if (IsForceActReadInstruction(bytes, 0)) return hook;
            if (IsForceActReadInstruction(bytes, 4)) return hook + 4;

            return hook;
        }

        private static bool IsForceActReadInstruction(byte[] bytes, int offset)
        {
            if (bytes.Length < offset + 7) return false;
            return bytes[offset] == 0x0F
                   && bytes[offset + 1] == 0xBE
                   && bytes[offset + 2] == 0x80
                   && bytes[offset + 4] == 0xE9
                   && bytes[offset + 5] == 0x00
                   && bytes[offset + 6] == 0x00;
        }

        private static IntPtr GetRepeatActPatchAddress(IntPtr instruction) =>
            instruction + 3;

        private static byte GetForceActOffsetByte() =>
            unchecked((byte)ChrIns.AiThinkOffsets.ForceAct);

        private static byte GetLastActOffsetByte() =>
            unchecked((byte)ChrIns.AiThinkOffsets.LastAct);

        public int GetCurrentAnimation() => chrInsService.GetCurrentAnimation(GetTargetChrIns());

        public void ToggleTargetingView(bool isTargetingViewEnabled) =>
            chrInsService.ToggleTargetView(GetTargetChrIns(), isTargetingViewEnabled);

        public bool IsTargetViewEnabled() => chrInsService.IsTargetViewEnabled(GetTargetChrIns());

        public void ToggleTargetNoDamage(bool isNoDamageEnabled) =>
            chrInsService.ToggleNoDamage(GetTargetChrIns(), isNoDamageEnabled);

        public bool IsNoDamageEnabled() => chrInsService.IsNoDamageEnabled(GetTargetChrIns());

        public void ToggleNoStagger(bool isEnabled)
        {
            var code = CodeCaveOffsets.Base + CodeCaveOffsets.TargetNoStagger;
            if (isEnabled)
            {
                var hookLoc = Hooks.TargetNoStagger;
                var lockedTarget = CodeCaveOffsets.Base + CodeCaveOffsets.TargetPtr;
                var bytes = AsmLoader.GetAsmBytes(AsmScript.TargetNoStagger);
                AsmHelper.WriteRelativeOffsets(bytes, [
                    (code + 0x5, lockedTarget, 7, 0x5 + 3),
                    (code + 0x17, hookLoc + 8, 5, 0x17 + 1)
                ]);
                memoryService.WriteBytes(code, bytes);
                hookManager.InstallHook(code, hookLoc,
                    [0x48, 0x8B, 0x41, 0x08, 0x83, 0x48, 0x2C, 0x08]);
            }
            else
            {
                hookManager.UninstallHook(code);
            }
        }

        public void KillAllBesidesTarget()
        {
            var worldChrMan = memoryService.Read<nint>(WorldChrMan.Base);
            var lockedTarget =
                memoryService.Read<nint>(CodeCaveOffsets.Base + CodeCaveOffsets.TargetPtr);
            var bytes = AsmLoader.GetAsmBytes(AsmScript.KillAll);

            AsmHelper.WriteImmediateDwords(bytes, [
                (WorldChrMan.PlayerIns, 0x18 + 3),
                (WorldChrMan.ChrInsByUpdatePrioBegin, 0x27 + 3),
                (WorldChrMan.ChrInsByUpdatePrioEnd, 0x2E + 3)
            ]);

            AsmHelper.WriteAbsoluteAddresses(bytes, [
                (lockedTarget, 0x4 + 2),
                (worldChrMan, 0xE + 2)
            ]);

            memoryService.AllocateAndExecute(bytes);
        }

        public void ToggleDisableAllExceptTarget(bool isEnabled)
        {
            var code = CodeCaveOffsets.Base + CodeCaveOffsets.DisableAllExceptTarget;
            if (isEnabled)
            {
                var lockedTargetPtr = CodeCaveOffsets.Base + CodeCaveOffsets.TargetPtr;
                var hookLoc = Hooks.ShouldUpdateAi;
                var bytes = AsmLoader.GetAsmBytes(AsmScript.DisableAllExceptTarget);

                AsmHelper.WriteRelativeOffsets(bytes, [
                    (code + 0x5, lockedTargetPtr, 7, 0x5 + 3),
                    (code + 0x14, hookLoc + 0x5, 5, 0x14 + 1)
                ]);

                memoryService.WriteBytes(code, bytes);
                hookManager.InstallHook(code, hookLoc, [0x48, 0x89, 0x5C, 0x24, 0x08]);
            }
            else
            {
                hookManager.UninstallHook(code);
            }
        }

        public int GetNpcThinkParamId() => chrInsService.GetNpcThinkParamId(GetTargetChrIns());
        public int GetNpcChrId() => chrInsService.GetChrId(GetTargetChrIns());
        public uint GetNpcParamId() => chrInsService.GetNpcParamId(GetTargetChrIns());

        public void ToggleNoHeal(bool isNoHealEnabled)
        {
            if (Hooks.NoHeal == 0) return;

            var code = CodeCaveOffsets.Base + CodeCaveOffsets.NoHeal;
            if (isNoHealEnabled)
            {
                var hook = Hooks.NoHeal;
                var codeBytes = AsmLoader.GetAsmBytes(AsmScript.NoHeal);
                var target = CodeCaveOffsets.Base + CodeCaveOffsets.TargetPtr;
                AsmHelper.WriteRelativeOffsets(codeBytes, [
                    (code + 5, target, 7, 5 + 3),
                    (code + 0x24, hook + 6, 5, 0x24 + 1)
                ]);
                memoryService.WriteBytes(code, codeBytes);
                hookManager.InstallHook(code, hook, new byte[]
                    { 0x89, 0x81, 0x38, 0x01, 0x00, 0x00 });
            }
            else
            {
                hookManager.UninstallHook(code);
            }
        }

        public ResistanceData GetAllResistances() => chrInsService.GetAllResistances(GetTargetChrIns());

        public bool[] GetImmunities() => chrInsService.GetImmunities(GetTargetChrIns());
        public float[] GetDefenses() => chrInsService.GetDefenses(GetTargetChrIns());
        public float GetDist() => chrInsService.GetDistBetweenChrs(playerService.GetPlayerIns(), GetTargetChrIns());
        public uint GetEntityId() => chrInsService.GetEntityId(GetTargetChrIns());


        public nint GetAiThinkPtr() =>
            memoryService.FollowPointers(CodeCaveOffsets.Base + CodeCaveOffsets.TargetPtr,
                [..ChrIns.AiThink], true);

        public void SetDrawCritView(bool enabled) => chrInsService.SetDrawCritView(GetTargetChrIns(), enabled);

        public void SetDrawBackstabView(bool enabled) => chrInsService.SetDrawBackstabView(GetTargetChrIns(), enabled);

        public bool IsDrawCritViewEnabled() => chrInsService.IsDrawCritViewEnabled(GetTargetChrIns());
        public bool IsDrawBackstabViewEnabled() => chrInsService.IsDrawBackstabViewEnabled(GetTargetChrIns());
    }
}
