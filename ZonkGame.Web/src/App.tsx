import { useEffect, useEffectEvent, useState, type CSSProperties } from 'react'
import { InviteDialog, LoginDialog, NewGameDialog, WaitingDialog } from './Dialogs'
import { getSelectedScore, isLoose, type Die, type Side } from './table'
import { useGame } from './useGame'

/** Places of the dice on the picture of the table, 1440 x 900 */
const YOUR_PLACES = [[506, 595], [649, 586], [798, 598], [573, 683], [723, 690], [870, 678]]
const OPPONENT_PLACES = [[521, 240], [663, 246], [808, 236], [586, 158], [734, 165], [874, 155]]
const TRAY = { left: 497, step: 80, yours: 487, opponents: 361 }
const SPRITE = 72

/** The picture covers the window, but the whole board and the note beside it stay visible */
const getScale = () =>
  Math.min(
    Math.max(window.innerWidth / 1440, window.innerHeight / 900),
    window.innerHeight / 800,
    window.innerWidth / 1410,
  )

function useScale() {
  const [scale, setScale] = useState(getScale)
  useEffect(() => {
    const update = () => setScale(getScale())
    window.addEventListener('resize', update)
    return () => window.removeEventListener('resize', update)
  }, [])
  return scale
}

function getDieStyle(die: Die, place: number, isYours: boolean): CSSProperties {
  const [x, y] =
    die.held === null
      ? (isYours ? YOUR_PLACES : OPPONENT_PLACES)[place]
      : [TRAY.left + die.held * TRAY.step, isYours ? TRAY.yours : TRAY.opponents]
  return { transform: `translate(${x}px, ${die.selected ? y - 5 : y}px)` }
}

function DieFace({ die, place, isYours }: { die: Die; place: number; isYours: boolean }) {
  const column = (die.held === null ? die.turn : 0) + (isYours ? 0 : 4)
  const isThrown = die.throws > 0 && die.held === null
  return (
    <i
      className={isYours ? 'yours' : undefined}
      style={{
        backgroundPosition: `${-SPRITE * column}px ${-SPRITE * (die.value - 1)}px`,
        // Two equal animations: changing the name starts it again
        animation: isThrown
          ? `${die.throws % 2 ? 'throw-a' : 'throw-b'} ${0.6 + place * 0.06}s cubic-bezier(.2, .7, .3, 1)`
          : 'none',
      }}
    />
  )
}

interface NoteProps {
  side: Side
  owner: 'you' | 'opponent'
  isWinner: boolean
  isHidden: boolean
}

function Note({ side, owner, isWinner, isHidden }: NoteProps) {
  return (
    <section
      className={`note ${owner}`}
      aria-label={owner === 'you' ? 'Ваш счёт' : 'Счёт соперника'}
      inert={isHidden}
    >
      <dl>
        <div className="total">
          <dt>Всего</dt>
          <dd>{isWinner ? <em aria-label={`${side.total}, победа`}>{side.total}</em> : side.total}</dd>
        </div>
        <div>
          <dt>Раунд</dt>
          <dd>{side.isLost ? <del>{side.turn}</del> : side.turn}</dd>
        </div>
        <div className="chosen">
          <dt>Выбрано</dt>
          <dd>{getSelectedScore(side)}</dd>
        </div>
      </dl>
    </section>
  )
}

export function App() {
  const game = useGame()
  const { table } = game
  const scale = useScale()
  const [cursor, setCursor] = useState(0)

  const dice = table?.you.dice ?? []
  const isDialogOpen = !game.isLoggedIn || game.isChoosing || game.invite !== null
  const canClose = table !== null

  const moveCursor = (step: number) => {
    if (!dice.some(isLoose)) return
    let next = cursor
    do next = (next + step + dice.length) % dice.length
    while (!isLoose(dice[next]))
    setCursor(next)
  }

  const onKey = useEffectEvent((event: KeyboardEvent) => {
    if (event.ctrlKey || event.metaKey || event.altKey) return
    if (isDialogOpen) {
      if (event.code === 'Escape' && game.isChoosing && !game.invite && canClose) game.closeChoice()
      return
    }

    const isOnButton = event.target instanceof Element && event.target.closest('button:not(.die)')
    switch (event.code) {
      case 'ArrowRight':
      case 'ArrowDown':
      case 'ArrowLeft':
      case 'ArrowUp':
        event.preventDefault()
        if (game.canSelect) moveCursor(event.code === 'ArrowRight' || event.code === 'ArrowDown' ? 1 : -1)
        break
      case 'Space':
      case 'Enter':
        if (isOnButton) return
        event.preventDefault()
        if (!event.repeat) game.toggle(cursor)
        break
      case 'KeyF':
        if (!event.repeat) game.act(true)
        break
      case 'KeyQ':
        if (!event.repeat) game.act(false)
        break
      case 'KeyN':
        if (!event.repeat) {
          event.preventDefault()
          game.openChoice()
        }
        break
    }
  })

  useEffect(() => {
    const listener = (event: KeyboardEvent) => onKey(event)
    window.addEventListener('keydown', listener)
    return () => window.removeEventListener('keydown', listener)
  }, [])

  // The die under the cursor could have been set aside
  const isCursorLost = game.canSelect && !(dice[cursor] && isLoose(dice[cursor]))
  useEffect(() => {
    if (isCursorLost) setCursor(Math.max(0, dice.findIndex(isLoose)))
  }, [isCursorLost, dice])

  return (
    <main style={{ '--scale': scale } as CSSProperties}>
      <div className="table" inert={isDialogOpen}>
        {table?.opponent.dice.map(
          (die, i) =>
            !die.hidden && (
              <div
                key={i}
                className={die.selected ? 'die selected' : 'die'}
                role="img"
                aria-label={`Кость соперника: ${die.value}${die.held === null ? '' : ', отложена'}`}
                style={getDieStyle(die, i, false)}
              >
                <DieFace die={die} place={i} isYours={false} />
              </div>
            ),
        )}
        {table?.you.dice.map(
          (die, i) =>
            !die.hidden && (
              <button
                key={i}
                type="button"
                className={[
                  'die',
                  die.selected && 'selected',
                  game.canSelect && isLoose(die) && 'active',
                  game.canSelect && i === cursor && 'cursor',
                ]
                  .filter(Boolean)
                  .join(' ')}
                aria-pressed={die.selected}
                aria-label={`Кость ${die.value}${die.held === null ? '' : ', отложена'}`}
                tabIndex={game.canSelect && isLoose(die) ? 0 : -1}
                style={getDieStyle(die, i, true)}
                onClick={() => game.toggle(i)}
                onFocus={() => isLoose(die) && setCursor(i)}
                onMouseEnter={() => isLoose(die) && setCursor(i)}
              >
                <DieFace die={die} place={i} isYours />
              </button>
            ),
        )}

        {table?.message && (
          <div className="strip">
            <span aria-live="polite">{table.message}</span>
            {game.isStalled && (
              <button type="button" onClick={game.retry}>
                Ещё раз
              </button>
            )}
          </div>
        )}
      </div>

      {table && <Note side={table.opponent} owner="opponent" isWinner={game.winner === 'opponent'} isHidden={isDialogOpen} />}
      {table && <Note side={table.you} owner="you" isWinner={game.winner === 'you'} isHidden={isDialogOpen} />}

      {table && (
        <nav className="keys" aria-label="Управление" inert={isDialogOpen}>
          <div>
            <span>
              <kbd>←</kbd> <kbd>→</kbd>
            </span>
            перейти к другой кости
          </div>
          <div>
            <span>
              <kbd>Пробел</kbd>
            </span>
            выбрать кость
          </div>
          <button type="button" aria-disabled={!game.canAct} onClick={() => game.act(true)}>
            <span>
              <kbd>F</kbd>
            </span>
            отложить и бросить ещё
          </button>
          <button type="button" aria-disabled={!game.canAct} onClick={() => game.act(false)}>
            <span>
              <kbd>Q</kbd>
            </span>
            отложить и закончить ход
          </button>
          <button type="button" className={game.isOver ? 'hint' : undefined} onClick={game.openChoice}>
            <span>
              <kbd>N</kbd>
            </span>
            новая партия
          </button>
        </nav>
      )}

      {!game.isLoggedIn && <LoginDialog onEnter={game.enter} />}
      {game.isLoggedIn && game.invite && game.inviteLink && (
        game.invite.isYours ? (
          <WaitingDialog target={game.invite.targetScore} link={game.inviteLink} onCancel={game.closeInvite} />
        ) : (
          <InviteDialog
            invite={game.invite}
            isLeaving={game.isAgainstPerson}
            onAccept={game.acceptInvite}
            onDecline={game.closeInvite}
          />
        )
      )}
      {game.isLoggedIn && game.isChoosing && !game.invite && (
        <NewGameDialog
          notice={game.notice}
          onStart={game.start}
          onInvite={game.sendInvite}
          onSurrender={game.isAgainstPerson ? game.surrender : undefined}
          onClose={canClose ? game.closeChoice : undefined}
          onLogOut={game.logOut}
        />
      )}
    </main>
  )
}
