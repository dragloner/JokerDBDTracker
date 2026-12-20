export const defaults: Record<string, string> = {
  HideEffectsPanelBind: 'H',
  ToggleChatBind: 'C',
  ToggleCommentsBind: 'V',
  AuraFarmSoundBind: 'Y',
  LaughSoundBind: 'U',
  PsiSoundBind: 'I',
  RespectSoundBind: 'O',
  SadSoundBind: 'P',
  DaUzhTochnoSoundBind: 'J',
  ...Object.fromEntries(
    Array.from('1234567890QWERT', (v, i) => ['Effect' + (i + 1) + 'Bind', /\d/.test(v) ? 'D' + v : v]),
  ),
}
const special: Record<string, string> = {
  Minus: 'OemMinus',
  Equal: 'OemPlus',
  Backquote: 'Oem3',
  BracketLeft: 'Oem4',
  BracketRight: 'Oem6',
  Backslash: 'Oem5',
  Semicolon: 'Oem1',
  Quote: 'Oem7',
  Comma: 'OemComma',
  Period: 'OemPeriod',
  Slash: 'Oem2',
  Backspace: 'Back',
  Delete: 'Delete',
  Home: 'Home',
  End: 'End',
  PageDown: 'Next',
  PageUp: 'Prior',
  Insert: 'Insert',
  NumpadAdd: 'Add',
  NumpadSubtract: 'Subtract',
  NumpadMultiply: 'Multiply',
  NumpadDivide: 'Divide',
  NumpadDecimal: 'Decimal',
}
export function fromCode(code: string) {
  if (/^Key[A-Z]$/.test(code)) return code.slice(3)
  if (/^(Digit|Numpad)\d$/.test(code)) return 'D' + code.slice(-1)
  if (/^F([1-9]|1\d|2[0-4])$/.test(code)) return code
  return special[code] ?? ''
}
const aliases: Record<string, string> = {
  OemSemicolon: 'Oem1',
  OemQuestion: 'Oem2',
  OemTilde: 'Oem3',
  OemOpenBrackets: 'Oem4',
  OemPipe: 'Oem5',
  OemCloseBrackets: 'Oem6',
  OemQuotes: 'Oem7',
  PageUp: 'Prior',
  PageDown: 'Next',
}
export const canonical = (key: string) => aliases[key] ?? key?.replace(/^NumPad(\d)$/, 'D$1')
export const prettyKey = (key: string) => canonical(key)?.replace(/^D(\d)$/, '$1')
export const editable = (e: KeyboardEvent) =>
  e.isComposing ||
  e.ctrlKey ||
  e.metaKey ||
  e.altKey ||
  e.shiftKey ||
  (e.target instanceof Element &&
    !!e.target.closest(
      'input:not([type=range]), textarea, select, [contenteditable=true], [role=textbox], [data-capture]',
    ))
