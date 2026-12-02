# Toast

`AppToast.razor` is one notification; `ToastHost.razor` is the single corner stack the app shell hosts; `ToastService` (in `AdAstra.Application/Notifications`) is what the rest of the app calls: `Toasts.Show(ToastKind.Success, "Saved.")`. Success and info toasts disappear after 6 s, errors stay until closed. Template `toast` (Tabler). The pass is visual only; the service is covered by `ToastServiceTests`. `ToastHost` is not placed in a page yet (the app shell, UI-10 to UI-12, hosts it) and needs `ToastService` registered as a singleton in `App.xaml.cs`.
