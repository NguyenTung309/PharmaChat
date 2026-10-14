# Huong dan su dung PharmaChat

## Dang nhap

1. Mo trinh duyet, truy cap http://localhost:3000
2. Nhap email va mat khau
3. Click **Dang nhap**

**Dang nhap mac dinh:**
- Email: admin@huyensongkhoe.com
- Mat khau: admin123

---

## Giao dien 3-panel

```
+------------------+---------------------------+-------------------+
| LEFT SIDEBAR     | MIDDLE: INBOX + CHAT      | RIGHT: PROFILE    |
| (nav, dark)      | (flex)                    | (sidebar)         |
|                  |                           |                   |
| Khach hang       | Conversation List         | Ho so KH          |
| San pham         | - Ten, tin nhan gan nhat  | - Ten, tuoi, SDT  |
| Bao cao          | - "AI dang tu van"        |                   |
|                  |                           | BO NHO AI         |
|                  | Chat Area                 | - Thuoc da mua    |
|                  | - Tin KH (trai)           | - Benh tien su    |
|                  | - Tin AI (phai)           | - Hien tai        |
|                  |                           |                   |
|                  | Input box                 |                   |
+------------------+---------------------------+-------------------+
```

---

## Xu ly cuoc tro chuyen (Sale)

### Xem danh sach khach hang

- Tab **Tat ca**: tat ca cuoc tro chuyen
- Tab **AI dang chat**: cuoc tro chuyen AI dang tu van
- Tab **Da hoan thanh**: cuoc tro chuyen da xu ly xong
- Loc theo Messenger / Instagram

### Theo doi AI tu van

- Nhan **"AI dang tu van"** tren moi cuoc tro chuyen
- Click vao cuoc tro chuyen de xem chi tiet
- AI tu dong tra loi khach hang 24/7

### Xem thong tin khach hang (Memory Panel)

Ben phai cua chat area:
- **Ho so KH**: ten, SDT, platform (Messenger/Instagram)
- **Bo nho AI**: thong tin AI nho ve khach
  - Benh nen / Trieu chung
  - San pham da quan tam
  - Yeu cau dac biet
  - Lich su tro chuyen
- **Confidence**: do tin cay cua AI nho (neu < 100%)

### Can interven khi nao?

AI tu dong xu ly tot. Can interven khi:
- Khach hang yeu cau noi voi nguoi that
- AI goi y "Vui long lien he bac si" (trieu chung nang)
- Van de ngoai pham vi tu van san pham

### Gui tin nhan tu cong

1. Click vao cuoc tro chuyen
2. Nhap tin nhan o o input ben duoi
3. Click gui hoac nhan Enter
4. Tin nhan hien mau khac voi tin AI

---

## Quan ly Knowledge Base (Admin)

### Truy cap

1. Click **Admin** o sidebar ben trai
2. Chon tab **KB**

### Tao module moi

1. Click **Tao module**
2. Nhap:
   - **Code**: ma module (vi du: san-pham, faq)
   - **Ten**: ten hien thi
   - **Mo ta**: mo ta ngan gon
3. Click **Tao**

### Cap nhat noi dung

1. Chon module can sua
2. Click vao version (dang Draft)
3. Sua noi dung Markdown
4. Click **Luu**

### Deploy version

1. Chon version can deploy
2. Click **Deploy**
3. Version truoc do tu dong archive

### Rollback

1. Chon version can rollback
2. Click **Rollback**
3. Version hien tai bi archive, version truoc do duoc deploy lai

---

## Quan ly Meta Integration (Admin)

### Ket noi Facebook

1. Vao Admin > Tab **Meta**
2. Click **Ket noi Facebook**
3. Dang nhap Facebook va cap quyen
4. Chon trang can ket noi

### Quan ly trang

- Xem trang da ket noi
- Dong bo trang moi
- Ngat ket noi khi can

---

## Self-learning (Admin)

### Xem goi y tu AI

1. Vao Admin > Tab **Self-learning**
2. Xem danh sach goi y tu AI
3. Moi goi y gom:
- Cau hoi tu khach hang
- Goi y cau tra loi
- Tan suat hoi (frequency)
- Trang thai: Pending / Approved / Reject

### Duyet goi y

1. Click **Duyet** de them goi y vao Knowledge Base
2. Click **Tu choi** de bo qua

### Tu dong duyet

- Admin co the bat/tat che tu dong duyet
- Neu bat, goi y voi frequency >= 3 tu dong vao KB

---

## Quan ly nguoi dung (Admin)

1. Vao Admin > Tab **Users**
2. Nhap thong tin:
   - Email
   - Mat khau
   - Ten hien thi
   - Chon vai tro (Admin/Sale)
3. Click **Dang ky**

---

## Cau hinh he thong (Admin)

### LLM Config

- Provider: OpenAI / Anthropic
- Model: gpt-5.5 / claude-sonnet
- Temperature, max tokens

### Embedding Config

- Model: text-embedding-3-large
- Dimension: 3072

---

## Phan loai san pham

| Loai | Vi du | Mo ta |
|---|---|---|
| TPCN | Boganic Premium | Thuc pham bo sung, khong can ke don |
| OTC | Khong co | Thuoc ban te quay, khong can ke don |

**Luu y:** AI chi tu van san pham chuc nang/TPCN, KHONG tu van thuoc ke don.

---

## Compliance

AI tu dong ap dung:
- **Disclaimer**: "Tham khao y kien bac si truoc khi dung" moi phan hoi ve san pham
- **Block Rx**: Tu choi tu van ve thuoc ke don
- **Severity detection**: Phat hien trieu chung nang → escalate ngay
- **Cure claim blocker**: Chan loi hua hanh "chua benh"