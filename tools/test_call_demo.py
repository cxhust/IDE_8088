#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
call_demo.bin 的指令级验证 (unicorn 8088 16 位模拟)
目的: 证明这个"带子函数的测试程序"压栈/出栈是真对的, 好让 IDE 堆栈页读到的是可靠现场。

跑法:  python tools\test_call_demo.py
"""
import os
import struct
import sys

try:
    from unicorn import Uc, UC_ARCH_X86, UC_MODE_16, UC_HOOK_CODE
    from unicorn.x86_const import (UC_X86_REG_AX, UC_X86_REG_BP, UC_X86_REG_DX,
                                   UC_X86_REG_EIP, UC_X86_REG_IP, UC_X86_REG_SP)
except ImportError:
    print("需要 unicorn: pip install unicorn")
    sys.exit(2)

HERE = os.path.dirname(os.path.abspath(__file__))
BIN = os.path.join(HERE, "..", "samples", "call_demo.bin")
BASE = 0x2000
SP0 = 0x7FFE

# lst 里的关键地址(段内偏移 -> 线性地址)
OFF_CALL_ADDREG = 0x06
OFF_CALL_ADDSTK = 0x12
OFF_ADDSTK_BODY = 0x3A        # mov ax, [bp+4]
OFF_CALL_LEVEL1 = 0x1C
OFF_LEVEL3 = 0x4E
OFF_OUT_LED = 0x2A
OFF_DONE = 0x2B
OFF_SUM = (0x52, 0x54, 0x56)

fails = []
passes = []
notes = []


def check(name, ok, detail=""):
    print(("  PASS  " if ok else "  FAIL  ") + name + ("" if ok else "   << " + str(detail)))
    if ok:
        passes.append(name)
    else:
        fails.append(name)


def word(mu, addr):
    return struct.unpack("<H", mu.mem_read(addr, 2))[0]


def run():
    code = open(BIN, "rb").read()
    print("镜像 %s  %d 字节" % (os.path.basename(BIN), len(code)))

    mu = Uc(UC_ARCH_X86, UC_MODE_16)
    mu.mem_map(0, 0x10000)
    mu.mem_write(BASE, code)

    mu.reg_write(UC_X86_REG_IP, BASE)
    mu.reg_write(UC_X86_REG_SP, SP0)

    state = {"level3": None, "frame": None, "led": [], "done": False}

    def hook(uc, address, size, user):
        op = uc.mem_read(address, 1)[0]
        off = address - BASE

        # ---- I/O: 直接改 PC 跳过, 只把端口和值记下来 ----
        if op in (0xEE, 0xE6, 0xEC, 0xE4):
            if op == 0xEE:      # out dx, al
                port, val = uc.reg_read(UC_X86_REG_DX) & 0xFFFF, uc.reg_read(UC_X86_REG_AX) & 0xFF
            elif op == 0xE6:    # out imm8, al
                port, val = uc.mem_read(address + 1, 1)[0], uc.reg_read(UC_X86_REG_AX) & 0xFF
            else:
                port, val = uc.reg_read(UC_X86_REG_DX) & 0xFFFF, 0xFF   # in
                uc.reg_write(UC_X86_REG_AX,
                             (uc.reg_read(UC_X86_REG_AX) & 0xFF00) | 0xFF)
            state["led"].append((port, val))
            uc.reg_write(UC_X86_REG_IP, address + size)
            return

        # ---- 停在 level3 第一条指令前, 快照整个栈 ----
        if off == OFF_LEVEL3 and state["level3"] is None:
            sp = uc.reg_read(UC_X86_REG_SP) & 0xFFFF
            state["level3"] = {
                "sp": sp,
                "w0": word(uc, sp), "w1": word(uc, (sp + 2) & 0xFFFF),
                "w2": word(uc, (sp + 4) & 0xFFFF), "w3": word(uc, (sp + 6) & 0xFFFF),
            }

        # ---- add_stack 建好帧之后, 检查 bp 帧布局 ----
        if off == OFF_ADDSTK_BODY and state["frame"] is None:
            bp = uc.reg_read(UC_X86_REG_BP) & 0xFFFF
            state["frame"] = {
                "bp": bp,
                "old_bp": word(uc, bp),
                "ret": word(uc, (bp + 2) & 0xFFFF),
                "arg1": word(uc, (bp + 4) & 0xFFFF),
                "arg2": word(uc, (bp + 6) & 0xFFFF),
            }

        if off == OFF_DONE:
            state["done"] = True
            uc.emu_stop()

    mu.hook_add(UC_HOOK_CODE, hook)
    mu.emu_start(BASE, 0, count=4000)

    # ---- 断言 ----
    print("\n[1] 停机与结果")
    check("跑到 done 的自循环", state["done"], "未到 done")
    check("SP 回到 7FFE(所有 RET 都弹干净)", (mu.reg_read(UC_X86_REG_SP) & 0xFFFF) == SP0,
          hex(mu.reg_read(UC_X86_REG_SP)))

    s1, s2, s3 = [word(mu, BASE + o) for o in OFF_SUM]
    check("sum1 = 0008h (寄存器传参 5+3)", s1 == 0x0008, hex(s1))
    check("sum2 = 0005h (栈传参 + 栈帧)", s2 == 0x0005, hex(s2))
    check("sum3 = 0103h (三层嵌套 100h+2+1)", s3 == 0x0103, hex(s3))

    print("\n[2] LED 输出")
    check("只写了一次端口", len(state["led"]) == 1, state["led"])
    if state["led"]:
        port, val = state["led"][0]
        check("端口 = 0000h (LED)", port == 0x0000, hex(port))
        check("值 = FCh (0103h 低字节 03h 取反)", val == 0xFC, hex(val))

    print("\n[3] 栈传参的栈帧 (add_stack 里 bp=%s)" % (hex(state["frame"]["bp"]) if state["frame"] else "?"))
    f = state["frame"]
    if f:
        check("bp = 7FF6h (push 2, push 3, call, push bp)", f["bp"] == 0x7FF6, hex(f["bp"]))
        check("[bp]   = 0000h 旧的 bp", f["old_bp"] == 0x0000, hex(f["old_bp"]))
        check("[bp+2] = 2015h 返回地址(call add_stack 的下一条)",
              f["ret"] == 0x2015, hex(f["ret"]))
        check("[bp+4] = 0003h 第一个参数(后压的那个)", f["arg1"] == 0x0003, hex(f["arg1"]))
        check("[bp+6] = 0002h 第二个参数", f["arg2"] == 0x0002, hex(f["arg2"]))
    else:
        check("抓到 add_stack 栈帧", False, "hook 没命中")

    print("\n[4] 三层嵌套最深处的栈 (进入 level3 时)")
    v = state["level3"]
    if v:
        check("SP = 7FF8h (7FFE - 3×2)", v["sp"] == 0x7FF8, hex(v["sp"]))
        check("7FF8 = 204Ah  level3 的返回地址", v["w0"] == 0x204A, hex(v["w0"]))
        check("7FFA = 2045h  level2 的返回地址", v["w1"] == 0x2045, hex(v["w1"]))
        check("7FFC = 201Fh  level1 的返回地址", v["w2"] == 0x201F, hex(v["w2"]))
        check("7FFE = 0000h  再往下是复位时的空栈", v["w3"] == 0x0000, hex(v["w3"]))
        for w in (v["w0"], v["w1"], v["w2"]):
            if not (BASE <= w < BASE + len(code)):
                check("返回地址都落在代码段 %04X-%04X" % (BASE, BASE + len(code) - 1), False, hex(w))
    else:
        check("抓到 level3 现场", False, "hook 没命中")

    print("\n=== IDE 堆栈页此时应显示 ===")
    if v:
        print("  SS:SP=0000:%04X → 线性 %04X   32 字 / 64 字节   疑似返回地址: %04X %04X %04X"
              % (v["sp"], v["sp"], v["sp"], (v["sp"] + 2), (v["sp"] + 4)))
        print("  >%04X  %04X %04X %04X 0000  |....EP....|"
              % (v["sp"], v["w0"], v["w1"], v["w2"]))
    print()
    print("结果: %d 通过, %d 失败" % (len(passes), len(fails)))
    return 0 if not fails else 1


if __name__ == "__main__":
    sys.exit(run())
