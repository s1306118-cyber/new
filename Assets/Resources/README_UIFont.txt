中文字型說明
------------
介面預設使用「作業系統內建的繁中字型」(微軟正黑體 / PingFang TC / Noto Sans CJK TC...)。
Windows、macOS、Android 通常不需設定;WebGL 與部分裝置沒有系統字型,中文會變方塊。

若要內嵌字型(最穩):
1. 下載 Noto Sans TC 的 .ttf(SIL OFL 授權,可商用)
2. 放入本資料夾,並命名為 UIFont.ttf
程式會優先載入 Resources/UIFont。
