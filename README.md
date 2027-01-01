# MSQThai — อ่าน MSQ ภาษาไทย ใน FFXIV
แปลบทสนทนาและ Cutscene ของ Main Scenario Quest (MSQ) ใน FFXIV เป็นภาษาไทย  

## วิธีติดตั้ง

### ขั้นที่ 1 — ติดตั้ง XIVLauncher
- ดาวน์โหลดไฟล์ `XIVLauncher-win-Setup.exe` จาก [Dalamud FAQ](https://goatcorp.github.io/faq/dalamud_troubleshooting.html)
<img width="315" height="121" alt="image" src="https://github.com/user-attachments/assets/49f2e8f6-a9d3-40b2-bc83-01d2be3f240d" />

- รันไฟล์ติดตั้งและทำตามขั้นตอน
- เปิดเกมผ่าน XIVLauncher แล้ว Login ตามปกติ
<img width="87" height="94" alt="image" src="https://github.com/user-attachments/assets/f2e2e62d-d004-4046-acac-c441e3f8cf43" />
<img width="250" height="205" alt="image" src="https://github.com/user-attachments/assets/47621e18-99c7-4961-96a8-422d7380d790" />



### ขั้นที่ 2 — เพิ่ม Repository ของ monkeymc
- เข้าเกม login ตัวละคร แล้วกด ESC
  
![Box](https://github.com/monkeymc/FFXIVMSQThai/raw/master/images/dalamud-settings.avif)
- เลือก Dalamud Settings (หรือพิมพ์ `/xlsettings` ใน chat)

![Box](https://github.com/monkeymc/FFXIVMSQThai/raw/master/images/experimental.avif)
- เปิดแท็บ Experimental
- ในช่อง "Custom Plugin Repositories" ให้วาง URL นี้:
```
https://raw.githubusercontent.com/monkeymc/FFXIVMSQThai/refs/heads/master/pluginmaster.json
```

![Box](https://github.com/monkeymc/FFXIVMSQThai/raw/master/images/box.avif)
- กดปุ่ม + เพื่อเพิ่ม แล้วกด Save and Close
<img width="722" height="49" alt="image" src="https://github.com/user-attachments/assets/32cd2137-4f56-4ebd-95e6-d99f9cb9004e" />



### ขั้นที่ 3 — ติดตั้ง MSQThai
- กดปุ่ม Esc แล้วคลิก “Dalamud Plugins” (หรือใช้คำสั่ง /xlplugins)
<img width="189" height="56" alt="image" src="https://github.com/user-attachments/assets/eabeeb6e-f288-4f24-8dc6-e97713b4aa0e" />

- คลิก “All plugins” แล้วเลื่อนลงไปหาหรือค้นหา MSQThai
<img width="631" height="137" alt="image" src="https://github.com/user-attachments/assets/a44fda1b-406d-4383-9d2e-b4235d9db78a" />

- คลิกที่ MSQThai จากนั้นคลิกติดตั้ง
<img width="110" height="47" alt="image" src="https://github.com/user-attachments/assets/cc2a589f-7248-41c2-82ef-0c757a5b02cf" />

- เริ่มเล่นเนื้อเรื่องต่อได้เลย บทสนทนาจะแสดงเป็นภาษาไทย

## หน้าตาในเกม
ข้อความไทยอยู่ในกล่องบทพูดของเกมเอง และเปลี่ยนกรอบตามคนพูดเหมือนต้นฉบับ บรรทัดที่ยังไม่มีคำแปลจะแสดงเป็นภาษาอังกฤษ ตัวเลือกคำตอบในคัตซีนและตอนคุยกับ NPC ในเควสต์ก็เช่นกัน ส่วนปุ่ม OK/Cancel เป็นภาษาอังกฤษ

![ซ้าย: บทพูดของ Meteion ขวา: ตัวเลือกคำตอบในคัตซีน ทั้งสองเป็นภาษาไทยในกล่องของเกม](images/dialogue.jpg)

## ปรับขนาดตัวหนังสือ
พิมพ์ `/thf` ตามด้วยขนาด 10–60 ใน chat ค่าเริ่มต้นคือ 36 บทที่ยาวเกินกล่องจะย่อลงให้พอดีเอง
```
/thf 38
```

## พบปัญหา หรือมีข้อเสนอแนะ
สร้าง [Issue บน GitHub](https://github.com/monkeymc/FFXIVMSQThai/issues) ได้เลยครับ 🙏
