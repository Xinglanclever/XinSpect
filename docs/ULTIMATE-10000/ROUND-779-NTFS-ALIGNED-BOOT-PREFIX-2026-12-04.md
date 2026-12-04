# R779：有界對齊的 NTFS 卷首原生讀取

2026-12-04，UTC。base365eb311364faa7ce388813dbe89b1ca1c49a133，來源3.36。固定U996–1000既有開機欄位讀取適配，沒有新U序號。Root單獨，禁止Agent；README十檔不改，不release／tag。

原native讀取只要求512B且使用未保證扇區對齊的managed陣列，4Kn路徑可能因長度或緩衝對齊失敗。現在以GenericRead／ShareReadWrite／NoBuffering及SafeFileHandle開系統卷冊，在新handle初始位移0做一次同步4096-byte ReadFile。配置69631B HGlobal，使其中4096-byte區段對齊64KiB；不依賴GC地址。固定64KiB是過度對齊策略，不是假稱量得硬體實體扇區。支援範圍仍限定既有512/1024/2048/4096-byte邏輯幾何，未驗實體描述符或超出此範圍的裝置。

ReadFile錯誤在釋放前保存；超過要求長度先拒絕，不做Copy；短成功保留實際長度、Data null，不能因前512B看似完整便成功。成功全長才Copy。HGlobal在同步呼叫真正返回後釋放，SafeFileHandle各路徑均關閉，包含配置或read例外；沒有呼叫端逾時後提前回收。沒有新增geometry查詢、重試或硬取消。

BootSectorReadResult新增RequestedBytes，舊建構預設512B保留。Collect拒絕要求／實得／陣列矛盾及超出64KiB接縫預算的metadata，短讀理由印真正要求長度。報告明列本次要求／實得，只解析前512B的已知BPB；native讀的是卷首4KiB，可跨多個邏輯扇區，其餘bytes不解碼。移除只讀磁區0的舊範圍宣稱；未解析備份開機磁區或MFT記錄，不列卷序號。兩條來源都經Windows卷冊通路，不能當獨立硬體驗證。

原始TRX確認新增10方法（5 Fact、5 Theory），共24案例通過。包括四種邏輯扇區頭、完整payload、指標與handle高位、對齊及配置範圍、短讀、失敗清理前錯誤保存、超長返回、無效開檔、配置／read例外、要求長度矛盾、呈現範圍，以及4Kn形狀的BPB／driver資料鏈。全數native介面是假實作，SafeFileHandle不擁有真OS handle；只配置並釋放本行程的小緩衝，不讀真卷冊。這是路徑適配與注入證據，沒有4Kn實機認證。

乾淨8353 Fact（含7 Property）＋1307 Theory＝9660方法；主樹含native候選為8368＋1319＝9687。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑294/294、0失敗／略過，測試／CLI建置exit0。新增24案例，boot95、native MFT事實45、native probe14及既有decoder／系統碟定位／來源／文件／scanner守門。33列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/ntfs-aligned-boot-prefix-clean-target01/及同名qualification；未跑full、實機或像素驗收。

原生規格核對：
https://learn.microsoft.com/en-us/windows/win32/fileio/file-buffering
https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-createfilew

未跑full或實機／像素；同步卷冊I/O沒有硬取消保證，未知物理扇區／平台矩陣仍須另驗。原memory-native／WPF像素失敗保留，full基線12094，R364 blocked、DWPD deferred。U1–1000未證實全部完成。
