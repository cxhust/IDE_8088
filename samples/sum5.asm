; ============================================================
;  BL2000 8088 单板机 - 数组求和示例
;  把 data 处 5 个字节相加, 结果写回 sum
;  格式: NASM  bin  装载地址 2000h
;  编译: nasm -f bin -o sum5.bin -l sum5.lst sum5.asm
; ============================================================
        bits 16
        org  2000h

start:
        mov  si, data            ; 源指针
        mov  cx, 5               ; 循环 5 次
        xor  ax, ax              ; 累加器清零
        mov dx,0
call  delay
        ;mov al,0fh
        out dx,al
         push ax
         push ax
         push ax
loop1:
        add  ax, [si]            ; 注意: DS 必须为 0000h (BDM 缺省现场已如此)
        inc  si
        loop loop1
        mov  [sum], ax           ; 存结果
here:
        jmp  here                ; 停机等待观察, 用 NMI 键或断点退出

delay:
      nop
      nop
      ret

data:   dw   0011h, 0022h, 0033h, 0044h,0055h
sum:    dw   0
