# R777：NTFS 讀取邊界與卷冊核對有效性

2026-12-04，UTC。basecffe8d5d77dc7ac9b832bf374fda38ff70efd659，來源3.36。Root單獨，禁止Agent；README十檔不改，不release／tag。固定U996–1000的既有NTFS來源與共用FSCTL邊界，不新增U序號。

原CreateFileW／DeviceIoControl／CloseHandle以uint傳HANDLE，現在P/Invoke使用SafeFileHandle及using保有指標寬度並於結束釋放。原本已有依returned裁切，本批保留，再補長度超出實配緩衝的拒絕，以及開卷冊之前的64KiB預算。短成功保持短緩衝，失敗不解析部分輸出；假native adapter直接覆蓋生產生命週期，不碰真裝置。

開機磁區Error優先於看似完整的Data；BytesRead必須非負、不超過陣列且涵蓋已知512-byte前綴。截斷／矛盾回ReadError；非零Win32錯誤保留權限／讀取分類。結尾標記錯、幾何無法解碼、總扇區0、必要MFT記錄大小無法解碼，不再默認Present，保留原始文字與原因，Unknown不帶數字。索引號誌0仍表示未宣告；這是本版確認策略，不宣稱缺標記的卷冊一定不能掛載。

MFT範圍改總扇區直接除每叢扇區，避免先乘位元組的UInt64溢位。在卷外不確認位置。只在隱去值的卷序號、扇區／叢幾何及範圍一致，且驅動起點非負、在卷內時核對；Unsigned磁區LCN不轉signed負數，保留同卷有效位置的真不一致。原測試卷不足以容納既有MFT786432，已改8000000扇區／1000000叢，使原正例自洽。

原始TRX確認新增14方法（6 Fact、8 Theory），共40案例通過。涵蓋錯誤碼優先、實際長度、較大sector前綴、六種不可信BPB、UInt64邊界、九種不可比、signed-wrap，以及fake高位handle、成功／失敗／短讀／超長／例外釋放／預算。既有結尾標記測試改為更嚴格Unknown＋null斷言。

乾淨來源8344 Fact（含7 Property）＋1295 Theory＝9639方法；主樹含native候選為8359＋1307＝9666。739服務／1910 C#／867頂層測試檔不變，方法與案例均非U完成率。集中clean-target01實跑216/216、0失敗／略過，測試／CLI建置exit0。新增40案例，NTFS開機磁區48及native probe14；另含既有卷冊／USN解碼與事實、系統碟定位、decoder及來源／文件／scanner守門。33列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/ntfs-read-validation-clean-target01/及同名qualification；未跑full、實機或像素驗收。

規格依SDK／SpecRef，另核對Microsoft Learn CreateFileW及NTFS_VOLUME_DATA_BUFFER：
https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-createfilew
https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-ntfs_volume_data_buffer

界線：未語義驗證全部native卷冊與USN欄位；boot native仍要求512-byte，4Kn對齊及大叢幾何另續。同步I/O沒有硬取消保證；未讀備份sector／MFT內容，不列卷序號。未跑full或實機／像素；原native-memory／WPF像素失敗保留，full基線12094，R364 blocked、DWPD deferred，U1–1000未證實完成。
