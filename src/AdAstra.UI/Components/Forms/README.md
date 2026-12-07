# Forms

Template `form-controls` (Tabler): `TextInput` (also textarea), `SelectInput`, `CheckInput` (checkbox, radio, switch). Each renders a label, the control and hint or validation feedback in Tabler's markup.

`SegmentedControl<TValue>` (template `segmented-control`): one value from a small set (`SegmentOption`: value, label, icon, disabled), drawn as Tabler's `.nav-segmented` but built as a radio group of buttons (Tabler's own radio inputs are `display:none`, out of the keyboard order). Optional label and hint, full width, `sm`/`lg`.

`NumberInput` (template `number-input`): Tabler's `.number-input` box with − and + buttons. Tabler draws it with JavaScript we do not ship (D-029), so `NumberStepper` holds the rules: step, min/max, rounding to the step's decimals, reading typed text with a dot whatever the Windows region, buttons off at a bound. Arrow Up/Down step; typed text is taken on leaving the field or Enter.

`PasswordField` (template `password-field`): label, input with a show/hide button, optional strength bar and rules hint. The bar is feedback only: `PasswordStrength` rates from `PasswordPolicy` (D-041), which stays the real rule.
