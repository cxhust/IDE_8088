; ============================================================
;  BL2000 8088 单板机 —— 带子函数的调用演示
;  用途: 配合 IDE 的「堆栈」页, 看 CALL/RET 与 PUSH/POP 怎么动栈
;  编译: nasm -f bin -o call_demo.bin -l call_demo.lst call_demo.asm
;  装载: 2000h  (DS=ES=SS=0000, SP=7FFE, 由 BDM 缺省现场保证)
; ============================================================
        bits 16
        org  2000h

start:
        ; --- 1) 寄存器传参: AX = AX + BX ---
        mov  ax, 0005h
        mov  bx, 0003h
        call add_reg              ; 进子函数前, 栈顶压入返回地址
        mov  [sum1], ax           ; sum1 = 0008h

        ; --- 2) 栈传参 + 标准栈帧: AX = [bp+4] + [bp+6] ---
        push 0002h                ; 被加数
        push 0003h                ; 加数
        call add_stack            ; 子函数里 push bp / mov bp,sp 建立帧
        add  sp, 4                ; 返回后由调用者清掉 2 个参数
        mov  [sum2], ax           ; sum2 = 0005h

        ; --- 3) 三层嵌套: level1 -> level2 -> level3 ---
        call level1               ; 最深时栈上同时压着 3 个返回地址
        mov  [sum3], ax           ; sum3 = 0103h

        ; --- 4) 结果低字节送 LED (0000h, 灌电流: 写 0 亮) ---
        mov  al, [sum3]
        not  al
        mov  dx, 0000h
        out  dx, al               ; 0103h -> 低字节 03h -> 取反 FCh

done:
        jmp  done                 ; 停在这里, 按板载 NMI 键或设断点退出

; ------------------------------------------------------------
; 子函数 1: AX = AX + BX, 顺便保护 CX (演示 PUSH/POP 现场保护)
; ------------------------------------------------------------
add_reg:
        push cx
        mov  cx, ax
        add  cx, bx
        mov  ax, cx
        pop  cx
        ret

; ------------------------------------------------------------
; 子函数 2: 栈传参, AX = [bp+4] + [bp+6]
;   调用约定: 调用者 push 参数, call, 返回后 add sp,4
; ------------------------------------------------------------
add_stack:
        push bp
        mov  bp, sp               ; bp 指向"保存的 bp", 参数在 [bp+4]/[bp+6]
        mov  ax, [bp+4]
        add  ax, [bp+6]
        pop  bp
        ret

; ------------------------------------------------------------
; 子函数 3/4/5: 三层嵌套, 每层都 call 下一层, 返回后各自加工 AX
; ------------------------------------------------------------
level1:
        call level2
        inc  ax
        ret

level2:
        call level3
        add  ax, 2
        ret

level3:
        mov  ax, 0100h
        ret

; ------------------------------------------------------------
; 数据区
; ------------------------------------------------------------
sum1:   dw   0
sum2:   dw   0
sum3:   dw   0
