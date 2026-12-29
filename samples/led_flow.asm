; ============================================================
;  BL2000 8088 单板机 —— LED 流水灯（独立示例）
;  输出端口: 0000h (8 位 LED, 写 0 点亮)
;  格式: NASM  bin  装载地址 2000h
;  编译: nasm -f bin -o led_flow.bin -l led_flow.lst led_flow.asm
; ============================================================
        bits 16
        org  2000h

LED     equ  0000h
DELAY   equ  0FFFFh              ; 延时计数值, 越大越慢

start:
        mov  dx, LED
        mov  al, 0FEh            ; 1111 1110 : 最低位 LED 亮
next:
        out  dx, al              ; 写 0 的点亮, 写完立即变化
        call delay
        rol  al, 1               ; 循环左移 -> 亮位向左移一位
        jmp  next                ; 死循环 : 流水不断

; ---- 简单延时 (CX 递减) ----
delay:
        push cx
        mov  cx, DELAY
dl1:
        loop dl1
        pop  cx
        ret
