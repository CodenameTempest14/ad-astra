# design/captures/phase-01/2026-12-01_s02/

`spike-webview2__dark__1366x768.png`: Playwright capture of the hello-world WPF + BlazorWebView window, taken by
`npm run spike-attach` after the P01-18a fix. 1366x768 like the templates: the script emulates the template
viewport through CDP (`Emulation.setDeviceMetricsOverride`, scale 1) and captures with `Page.captureScreenshot`.
Viewed by eye: whole page present, nothing cropped. Evidence for P01-CLOSE-02.
