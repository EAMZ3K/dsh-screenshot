/**
 * Client half of the screenshot bundle.
 *
 * A compact, outline-only camera control in the composer tool row, right next
 * to the model picker. Clicking it opens a small two-row menu that picks how
 * the capture treats this window:
 *
 *   - 保留当前界面  the window stays in the shot (crop the conversation itself)
 *   - 不保留当前界面  the window steps aside while capturing the desktop behind
 *
 * The last choice is remembered as the ticked item. After the native helper
 * (scripts/DshShot.cs) finishes, the PNG is handed to the composer as a pending
 * attachment through the document-level drop target the attachment surface
 * installs: it uploads and previews exactly like a dropped file, and nothing is
 * sent until the user submits.
 */
window.__ModuleLoader__.load({
  id: '@local/dsh-screenshot',
  factory(require) {
    const React = require('react')
    const ReactDOM = require('react-dom')
    const h = React.createElement

    const NS = 'dsh-screenshot'
    const MODE_KEY = 'dsh-screenshot:mode'
    const MENU_WIDTH = 280

    /**
     * The options panel is deliberately plain white rather than theme-derived:
     * in a light shell the overlay tokens read as tinted grey, and this menu is
     * a small transient surface where a flat white card looks right.
     */
    const SURFACE = {
      panel: '#ffffff',
      border: 'rgba(0, 0, 0, .12)',
      text: '#1f2023',
      muted: '#6b7280',
      rowHover: '#f3f4f6',
      accent: '#2f6feb',
      shadow: '0 10px 28px rgba(0, 0, 0, .18)',
    }

    const zh = {
      button: '截图',
      busy: '正在截图…',
      hint: '截图：选择是否保留当前界面',
      failed: '截图失败',
      menuTitle: '截图方式',
      optionKeep: '保留当前界面',
      optionKeepHint: '截图中保留本窗口，适合直接截对话界面',
      optionHide: '不保留当前界面',
      optionHideHint: '暂时隐藏本窗口，截取桌面或其他窗口',
    }

    const en = {
      button: 'Screenshot',
      busy: 'Capturing…',
      hint: 'Screenshot: choose whether to keep the current window',
      failed: 'Screenshot failed',
      menuTitle: 'Capture mode',
      optionKeep: 'Keep current window',
      optionKeepHint: 'The window stays in the shot; crop the conversation itself',
      optionHide: 'Hide current window',
      optionHideHint: 'The window steps aside while you crop the desktop or other windows',
    }

    /** Live translator; replaced with the locale-bound one during apply. */
    let t = (key) => key
    let noteTimer = 0

    function readMode() {
      try {
        return localStorage.getItem(MODE_KEY) === 'keep' ? 'keep' : 'hide'
      } catch {
        return 'hide'
      }
    }

    function writeMode(mode) {
      try {
        localStorage.setItem(MODE_KEY, mode)
      } catch {
        // a blocked storage quota only costs the remembered choice
      }
    }

    /** Hand one PNG to the composer as a pending attachment. */
    function attachImage(dataUrl, name) {
      const comma = dataUrl.indexOf(',')
      const binary = atob(dataUrl.slice(comma + 1))
      const bytes = new Uint8Array(binary.length)
      for (let index = 0; index < binary.length; index += 1) bytes[index] = binary.charCodeAt(index)

      const file = new File([bytes], name, { type: 'image/png' })
      const transfer = new DataTransfer()
      transfer.items.add(file)

      // The attachment surface owns a document-level drop target and routes the
      // files to the composer's intake; nothing here depends on its internals.
      const event = new DragEvent('drop', { bubbles: true, cancelable: true, dataTransfer: transfer })
      document.body.dispatchEvent(event)
    }

    function stamp() {
      const now = new Date()
      const pad = (value) => String(value).padStart(2, '0')
      return `${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`
    }

    /** Fixed positioning data for a card that opens upward, right-aligned to the icon. */
    function measureAnchor(button) {
      if (button === null) return null
      const rect = button.getBoundingClientRect()
      return {
        right: Math.max(8, window.innerWidth - rect.right),
        bottom: Math.max(8, window.innerHeight - rect.top + 8),
      }
    }

    function ModeRow({ active, label, hint, onPick }) {
      const [hover, setHover] = React.useState(false)
      return h(
        'button',
        {
          type: 'button',
          role: 'menuitemradio',
          'aria-checked': active,
          onClick: onPick,
          onMouseEnter: () => setHover(true),
          onMouseLeave: () => setHover(false),
          style: {
            display: 'block',
            width: '100%',
            padding: '7px 8px',
            border: 'none',
            borderRadius: 8,
            background: hover ? SURFACE.rowHover : 'transparent',
            color: SURFACE.text,
            textAlign: 'left',
            cursor: 'pointer',
            fontFamily: 'inherit',
            boxSizing: 'border-box',
          },
        },
        h(
          'span',
          {
            style: {
              display: 'flex',
              alignItems: 'center',
              gap: 6,
              fontSize: 13,
              lineHeight: '18px',
              fontWeight: active ? 600 : 500,
            },
          },
          h(
            'span',
            {
              'aria-hidden': 'true',
              style: {
                width: 12,
                flex: '0 0 12px',
                color: SURFACE.accent,
                opacity: active ? 1 : 0,
              },
            },
            '✓',
          ),
          label,
        ),
        h(
          'span',
          {
            style: {
              display: 'block',
              marginLeft: 18,
              fontSize: 11.5,
              lineHeight: '16px',
              color: SURFACE.muted,
            },
          },
          hint,
        ),
      )
    }

    function SnipButton() {
      const [phase, setPhase] = React.useState('idle')
      const [note, setNote] = React.useState('')
      const [hover, setHover] = React.useState(false)
      const [open, setOpen] = React.useState(false)
      const [mode, setMode] = React.useState(readMode)
      const [anchor, setAnchor] = React.useState(null)
      const buttonRef = React.useRef(null)
      const menuRef = React.useRef(null)

      React.useEffect(
        () => () => {
          if (noteTimer !== 0) {
            clearTimeout(noteTimer)
            noteTimer = 0
          }
        },
        [],
      )

      const flash = React.useCallback((message) => {
        setNote(message)
        setPhase('error')
        if (noteTimer !== 0) clearTimeout(noteTimer)
        noteTimer = setTimeout(() => {
          noteTimer = 0
          setPhase('idle')
          setNote('')
        }, 6000)
      }, [])

      const capture = React.useCallback(
        async (chosen) => {
          if (phase === 'busy') return
          setOpen(false)
          setPhase('busy')
          setNote('')
          try {
            const response = await fetch('/dsh-screenshot/snip', {
              method: 'POST',
              headers: { 'content-type': 'application/json' },
              body: JSON.stringify({ title: document.title, hide: chosen === 'hide' }),
            })
            const payload = await response.json().catch(() => null)
            if (payload === null) {
              flash(t('failed'))
              return
            }
            if (payload.ok !== true) {
              if (payload.reason === 'cancelled') {
                setPhase('idle')
                return
              }
              flash(payload.message || t('failed'))
              return
            }
            attachImage(payload.dataUrl, `screenshot-${stamp()}.png`)
            setPhase('idle')
          } catch (error) {
            flash(String(error && error.message ? error.message : error))
          }
        },
        [phase, flash],
      )

      React.useEffect(() => {
        if (!open) return undefined
        const onPointerDown = (event) => {
          const target = event.target
          if (buttonRef.current !== null && buttonRef.current.contains(target)) return
          if (menuRef.current !== null && menuRef.current.contains(target)) return
          setOpen(false)
        }
        const onKeyDown = (event) => {
          if (event.key === 'Escape') setOpen(false)
        }
        const close = () => setOpen(false)
        document.addEventListener('mousedown', onPointerDown, true)
        document.addEventListener('keydown', onKeyDown, true)
        window.addEventListener('resize', close)
        window.addEventListener('blur', close)
        return () => {
          document.removeEventListener('mousedown', onPointerDown, true)
          document.removeEventListener('keydown', onKeyDown, true)
          window.removeEventListener('resize', close)
          window.removeEventListener('blur', close)
        }
      }, [open])

      const toggle = () => {
        if (phase === 'busy') return
        if (open) {
          setOpen(false)
          return
        }
        const next = measureAnchor(buttonRef.current)
        if (next !== null) setAnchor(next)
        setOpen(true)
      }

      const pick = (chosen) => {
        setMode(chosen)
        writeMode(chosen)
        capture(chosen)
      }

      const busy = phase === 'busy'
      const tint =
        phase === 'error'
          ? 'var(--dsw-alias-state-error-primary)'
          : busy
            ? 'var(--dsw-alias-brand-primary)'
            : 'var(--dsw-alias-label-secondary)'

      const menu =
        open && anchor !== null
          ? ReactDOM.createPortal(
              h(
                'div',
                {
                  ref: menuRef,
                  role: 'menu',
                  'aria-label': t('menuTitle'),
                  style: {
                    position: 'fixed',
                    right: anchor.right,
                    bottom: anchor.bottom,
                    width: MENU_WIDTH,
                    zIndex: 2147483000,
                    boxSizing: 'border-box',
                    padding: 5,
                    borderRadius: 12,
                    background: SURFACE.panel,
                    border: `1px solid ${SURFACE.border}`,
                    boxShadow: SURFACE.shadow,
                    fontFamily: 'inherit',
                  },
                },
                h(
                  'div',
                  {
                    style: {
                      padding: '5px 9px 6px',
                      fontSize: 11,
                      lineHeight: '15px',
                      fontWeight: 600,
                      color: SURFACE.muted,
                    },
                  },
                  t('menuTitle'),
                ),
                h(ModeRow, {
                  active: mode === 'keep',
                  label: t('optionKeep'),
                  hint: t('optionKeepHint'),
                  onPick: () => pick('keep'),
                }),
                h(ModeRow, {
                  active: mode === 'hide',
                  label: t('optionHide'),
                  hint: t('optionHideHint'),
                  onPick: () => pick('hide'),
                }),
              ),
              document.body,
            )
          : null

      const alert =
        phase === 'error' && note !== '' && anchor !== null && !open
          ? ReactDOM.createPortal(
              h(
                'div',
                {
                  role: 'alert',
                  style: {
                    position: 'fixed',
                    right: anchor.right,
                    bottom: anchor.bottom,
                    zIndex: 2147483000,
                    maxWidth: 300,
                    boxSizing: 'border-box',
                    padding: '7px 10px',
                    borderRadius: 8,
                    background: SURFACE.panel,
                    border: `1px solid ${SURFACE.border}`,
                    boxShadow: SURFACE.shadow,
                    color: '#b42318',
                    fontSize: 12,
                    lineHeight: '17px',
                    fontFamily: 'inherit',
                  },
                },
                note,
              ),
              document.body,
            )
          : null

      return h(
        'span',
        { style: { display: 'inline-flex', alignItems: 'center', marginRight: 2 } },
        h(
          'button',
          {
            ref: buttonRef,
            type: 'button',
            className: 'dsh-screenshot-button',
            title: busy ? t('busy') : t('hint'),
            'aria-label': busy ? t('busy') : t('button'),
            'aria-haspopup': 'menu',
            'aria-expanded': open || undefined,
            'aria-busy': busy || undefined,
            disabled: busy,
            onClick: toggle,
            onMouseEnter: () => setHover(true),
            onMouseLeave: () => setHover(false),
            style: {
              display: 'inline-flex',
              alignItems: 'center',
              justifyContent: 'center',
              width: 24,
              height: 24,
              padding: 0,
              border: 'none',
              borderRadius: 6,
              background: open || hover ? 'var(--dsw-alias-bg-layer-2)' : 'transparent',
              color: tint,
              cursor: busy ? 'progress' : 'pointer',
              opacity: busy ? 0.55 : 1,
              transition: 'background .12s ease-out, color .12s ease-out',
            },
          },
          h(
            'svg',
            {
              width: 16,
              height: 16,
              viewBox: '0 0 16 16',
              fill: 'none',
              'aria-hidden': 'true',
              style: { display: 'block' },
            },
            // Outline-only video camera: a rounded body and a flared lens.
            h('rect', {
              x: 1.3,
              y: 4.2,
              width: 9.2,
              height: 7.6,
              rx: 1.5,
              stroke: 'currentColor',
              strokeWidth: 1.35,
            }),
            h('path', {
              d: 'M10.5 7 14.5 4.9v6.2L10.5 9',
              stroke: 'currentColor',
              strokeWidth: 1.35,
              strokeLinecap: 'round',
              strokeLinejoin: 'round',
            }),
          ),
        ),
        menu,
        alert,
      )
    }

    return {
      inject: ['slots', 'locale'],
      apply(ctx) {
        ctx.effect(() => ctx.locale.register(NS, 'zh', zh))
        ctx.effect(() => ctx.locale.register(NS, 'en', en))
        const translate = ctx.locale.bind(NS)
        t = (key) => translate(key)

        ctx.slots.inject('conversation.input.right', () =>
          ctx.slots.register(
            { name: 'conversation.input.right', id: 'dsh-screenshot', order: 90 },
            SnipButton,
          ),
        )
      },
    }
  },
})
