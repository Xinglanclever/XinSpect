# R395 CLI產品摘要翻譯與輸出狀態（2026-12-01）

## 目的與現況

R394完整回歸後的後補文件gate曾先通過：postdocs02為983/983、0失敗／略過，2,560項輸入及8 DLL零漂移。另一份獨立fresh postdocs03隨後為982/983、1失敗／0略過，失敗在XinSpectCliTests.CLI文字輸出包裝器：此輪nw.icc.summary留下中文；更早postdocs01同測試在nw.edid.summary留中文。兩份原TRX與result/freeze均保留；同一測試孤立fresh執行1/1通過。這些失敗不能直接證明regex逾時，因為CliLocalization.Current是程序級可變狀態，測試亦會切換語言；現有TRX未記錄RegexMatchTimeoutException。

目前模板匹配改用NonBacktracking regex及16,384字元輸入上限，MatchValues在上限內不依賴牆鐘逾時；超過上限的產品文字視為不透明原文，不再以句子／分隔符拆開翻譯。這消除了原先25毫秒有限regex期限造成的排程敏感路徑，但CLI語言仍是程序級狀態，完整測試仍須保留與驗證。EDID和ICC均有明確的本機英文模板。

## 修改範圍

Services/UiTextTranslation.cs保留有限輸入長度與NonBacktracking比對，將匹配風險由牆鐘期限改為可預測的輸入邊界；未知文字、provider payload及超長產品文字如實保留。Tests/XinSpectCliTests.cs加入EDID和ICC摘要的精確英文斷言，UiTextTranslationTests.cs另覆蓋匹配回退、已知摘要及超長可匹配前綴的保留行為。

## 驗證與證據

- focused03：34/34通過，含XinSpectCliTests與UiTextTranslationTests；輸出為獨立BaseOutputPath，並覆蓋超長且原本可匹配的「來源：{0}」模板文字保持不透明。
- prefull04：983/983通過，測試／CLI建置成功，2,561項輸入 drift 為0；DLL before/after map為空，不宣稱DLL零漂移。
- full02：11,090/11,090通過、0失敗／略過，測試／CLI建置成功，2,561項輸入 drift 為0；DLL before/after map為空，不宣稱DLL零漂移。
- full03：補強超長模板測試後11,090/11,090通過、0失敗／略過，測試／CLI建置成功；只保存TRX與日誌，沒有同輪來源／DLL前後雜湊，不宣稱零漂移。
- scanner02：獨立scanner export與160列ledger逐鍵相等，1/1通過；2,561項輸入 drift 為0，但DLL before/after map為空，不宣稱DLL零漂移。7筆R394舊命中已由前輪對帳移除，零新增。
- postdocs05：983/983通過、0失敗／略過，測試／CLI建置成功，2,561項輸入 drift 為0；DLL before/after map為空，不宣稱DLL零漂移。
- postdocs06：983/983通過、0失敗／略過，測試／CLI建置成功；沒有同輪來源／DLL前後雜湊，且早於後續收口文字，不宣稱驗過最終文件或零漂移。
- postdocs07：修正後文件 gate 以帶尾斜線輸出路徑實跑983/983、0失敗／略過，測試／CLI建置exit0，2,561項來源輸入及8 DLL前後SHA-256零漂移。

196d57d6曾把full03／postdocs06寫成2,561輸入及8 DLL零漂移；這項宣稱缺少同輪證據，於本次接續更正。qualification-r395-final.json只固定其TRX／日誌hash，不能取代未建立的前後凍結。fresh full04現已以帶尾斜線輸出路徑完成凍結：11,090/11,090、0失敗／略過，測試／CLI建置exit0，2,561項來源輸入及8 DLL前後SHA-256零漂移。

R394的11,088/11,088 full01、postdocs02及postdocs03失敗證據保持各自原始凍結狀態。R395不新增採集器，不執行硬體／原生讀取，不修改版號，不發release。R364仍blocked；DWPD期間與精度仍暫緩。
