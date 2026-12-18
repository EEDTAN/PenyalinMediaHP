# Penyalin Foto & Video HP

[![Donasi lewat Sociabuzz](https://img.shields.io/badge/Donasi-Sociabuzz-ff5c6c?style=for-the-badge)](https://sociabuzz.com/ewrofficial/tribe)

Aplikasi Windows kecil untuk menyalin foto dan video dari HP Android ke laptop lewat kabel USB. File di HP tidak pernah dihapus.

![Tampilan aplikasi](tampilan.png)

## Cara pakai

1. Sambungkan HP ke laptop dengan kabel USB, lalu buka kunci HP.
2. Jalankan `PenyalinMediaHP.exe`. HP akan muncul sendiri di kotak **1 HP**.
3. Klik **Pindai HP**.
4. Centang file yang mau disalin. Bisa juga klik **Pilih semua**, cari nama file, atau saring berdasarkan jenis dan tanggal.
5. Pilih folder tujuan dan cara menyusunnya, lalu klik **Salin ke laptop**.

Ada dua mode sambungan:

| Mode | Syarat | Kecepatan |
|---|---|---|
| Cepat (ADB) | USB debugging aktif di HP. Klik **Siapkan ADB** sekali untuk mengunduh ADB resmi dari Google. | Cepat |
| Lambat (Transfer file / MTP) | HP dalam mode "Transfer file" | Lambat untuk ribuan file |

Cara menyalakan USB debugging: Pengaturan > Tentang ponsel > ketuk "Nomor build" 7 kali, lalu buka Opsi pengembang dan aktifkan "USB debugging". Waktu HP disambungkan, tap **Izinkan**.

## Fitur

- Tampilan gelap dengan tiga langkah: HP, Pilih, Simpan.
- HP terdeteksi otomatis waktu kabel dicolok atau dicabut.
- Pencarian nama/folder, filter foto atau video, dan filter tanggal (hari ini, 7 hari, 30 hari, tahun ini).
- Kolom bisa diurutkan dengan klik judulnya. Bawaannya yang terbaru di atas.
- Kolom **Di laptop** menandai file yang sudah pernah disalin. File itu bisa disembunyikan dari daftar.
- Tiga cara menyusun hasil: sesuai folder HP, per bulan (`2026-12`, `2026-11`, ...), atau semua dalam satu folder.
- Saat menyalin, terlihat kecepatan dan perkiraan sisa waktu.
- Ruang kosong di disk dicek dulu sebelum mulai.
- Tanggal file di laptop disamakan dengan tanggal di HP, jadi urutan di galeri tetap benar.
- Folder tujuan dan cara menyusun disimpan, jadi tidak perlu diatur ulang.
- File yang sudah ada (nama dan ukuran sama) dilewati, tidak disalin dua kali.
- File yang gagal dibaca dicoba ulang dengan `pull`, `cat`, lalu `dd`. Hasil `dd` diberi nama `(hasil-dd-periksa)` karena isinya belum tentu utuh.
- Laporan akhir menampilkan daftar file bermasalah dan tombol **Buka folder hasil**.

Catatan: penanda "sudah ada" mengikuti cara menyusun yang sedang dipilih. Kalau dulu menyalin dengan "sesuai folder HP" lalu ganti ke "per bulan", file lama akan dianggap belum ada dan bisa tersalin lagi.

## Membuat EXE

Tidak perlu Visual Studio. Compiler C# sudah ada di Windows (.NET Framework 4.x).

```
build.bat
```

Hasilnya `PenyalinMediaHP.exe` di folder yang sama.

## Batasan

- Hanya penyimpanan internal bersama (`/storage/emulated/0`) yang dipindai di mode ADB. Folder `Android/data` dan file tersembunyi dilewati.
- Mode pemulihan `dd` mengisi bagian yang gagal dibaca dengan nol. Itu upaya penyelamatan, bukan perbaikan. Simpan file asli di HP.
