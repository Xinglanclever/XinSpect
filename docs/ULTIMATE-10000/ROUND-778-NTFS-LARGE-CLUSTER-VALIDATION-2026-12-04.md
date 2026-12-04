# R778：NTFS 大叢集編碼及 MFT 資料有效性

2026-12-04，UTC。basefdbfbfd4cb6d939f137fc3838a81d4b1293a64d4，來源3.36。固定U996–1000及其既有native MFT前置資料。Root單獨，禁止Agent，README十檔不改，不release／tag。

BPB的每叢扇區先解碼：1–128二位冪直接取值，0xF4–0xFF取2^(256−號誌)，再以512/1024/2048/4096-byte扇區及每叢2MiB上限判定本版可用幾何。原始號誌保留，顯示與MFT範圍都使用解碼後扇區數，不把0xF4當244扇區。正數MFT／index叢數須二位冪且換算落在本版512–65536 B支援範圍，負指數範圍保持；超出回未知，不製造似是而非的大小。

新增VolumeDataIssue，對本版實際消費的native欄位做矛盾檢查：卷冊範圍正值、自由叢在0..總叢、幾何及記錄大小可確認、MFT長度非負、起點在卷內、長度不超過可表示容量。叢界線以除法檢查，容量乘法先驗上限。ParseVolumeData仍保留原始欄位，不把成功解析等同有效。MftZone／TotalReserved／延伸版型／USN語義未在本批驗證範圍。

native MFT採集優先保留Error，驗證後才交出同輪driverSide；無效輸出為ReadError、numeric null、driverSide null，不能流入開機磁區對帳。Boot側亦驗證外部注入driver。已用百分比不再以總叢0回填假0；EstimateRecords拒絕負長度、未支援大小，保留真0與向下取整。沒有新增native查詢、裝置存取或硬取消。原native正例的扇區／幾何全為0，現補成自洽8000扇區／1000叢、MFT100／200；既有估算與界線斷言保持。

原始TRX確認新增11方法（4 Fact、7 Theory），共54案例通過。涵蓋12組叢號誌與2MiB邊界、6組record/index大小、3組大叢跨服務呈現、2個native→boot資料鏈、18種native矛盾、錯誤優先、真零、長度容量相等／超過與Int64算術邊界；合成極值不代表實體卷冊支援。

乾淨8348 Fact（含7 Property）＋1302 Theory＝9650方法，主樹含native候選為8363＋1314＝9677。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑270/270、0失敗／略過，測試／CLI建置exit0。新增54案例，boot71、native MFT事實45、native probe14及既有decoder／系統碟定位／來源／文件／scanner守門。33列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/ntfs-large-cluster-validation-clean-target01/及同名qualification；未跑full、實機或像素驗收。

主要規格與上游核對：
https://raw.githubusercontent.com/torvalds/linux/master/fs/ntfs3/super.c （ntfs_init_from_boot，2026-12-04）
https://learn.microsoft.com/en-us/windows-server/storage/file-server/ntfs-overview （叢上限2MB，實際支援仍依OS版本／平台）
https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-ntfs_volume_data_buffer

4Kn原生讀取對齊仍未適配；能解碼4096-byte扇區頭不等於native512-byte讀取成功。未讀備份sector／MFT內容、不輸出卷序號，不從BPB捏造建立時間。未跑full或實機／像素；原memory-native／WPF像素失敗保留，full基線12094，R364 blocked、DWPD deferred。U1–1000未證實全部完成。
