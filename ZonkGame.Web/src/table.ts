import type { GameEvent, PlayState } from './api'

export interface Die {
  value: number
  /** The place in the tray of set aside dice, null while the die is on the board */
  held: number | null
  selected: boolean
  /** Not on the table: after a reload the server does not tell which dice were set aside */
  hidden: boolean
  /** Which of the 4 drawn angles to show */
  turn: number
  /** Changes with every throw to start the animation again, 0 if the die was not thrown */
  throws: number
}

export interface Side {
  total: number
  turn: number
  dice: Die[]
}

/** What the player sees, changes event by event */
export interface Table {
  gameId: string
  youId: string
  target: number
  you: Side
  opponent: Side
  message: string
}

const DICE_COUNT = 6

const createDice = (): Die[] =>
  Array.from({ length: DICE_COUNT }, (_, i) => ({
    value: i + 1,
    held: null,
    selected: false,
    hidden: false,
    turn: i % 4,
    throws: 0,
  }))

export const isLoose = (die: Die) => die.held === null && !die.hidden

export function createTable(state: PlayState): Table {
  return {
    gameId: state.gameId,
    youId: state.you.playerId,
    target: state.targetScore,
    you: { total: 0, turn: 0, dice: createDice() },
    opponent: { total: 0, turn: 0, dice: createDice() },
    message: '',
  }
}

function throwDice(dice: Die[], values: number[]): Die[] {
  // All six are thrown at the start of a turn and after every die was set aside
  const all = values.length === DICE_COUNT
  const canThrow = (die: Die) => all || isLoose(die)
  const isKnown = dice.filter(canThrow).length === values.length

  let next = 0
  return dice.map((die, place) => {
    if (isKnown ? !canThrow(die) : place >= values.length)
      return isKnown ? die : { ...die, held: null, selected: false, hidden: true }
    const value = values[next++]
    return {
      value,
      held: null,
      selected: false,
      hidden: false,
      turn: Math.floor(Math.random() * 4),
      throws: die.throws + 1,
    }
  })
}

function setAside(dice: Die[], values: number[]): Die[] {
  const next = dice.map((die) => ({ ...die }))
  let place = next.filter((die) => die.held !== null).length
  for (const value of values) {
    // Several dice can have the same value, take the ones the player pointed at
    const same = next.filter((die) => isLoose(die) && die.value === value)
    const die = same.find((candidate) => candidate.selected) ?? same[0]
    if (die) die.held = place++
  }
  return next.map((die) => ({ ...die, selected: false }))
}

export function applyEvent(table: Table, event: GameEvent): Table {
  const isYou = event.playerId === table.youId
  const key = isYou ? 'you' : 'opponent'
  const before = table[key]
  let { dice } = before
  let { message } = table

  switch (event.type) {
    case 'DiceRolled':
      dice = throwDice(dice, event.dice)
      message = isYou ? 'Ваш ход' : 'Ходит соперник'
      break
    case 'DiceSelected':
      dice = setAside(dice, event.dice)
      break
    case 'TurnFailed':
      message = isYou ? 'Зонк! Очки за ход сгорели' : 'У соперника зонк'
      break
    case 'TurnStopped':
      message = `${isYou ? 'Вы забрали' : 'Соперник забрал'} ${event.turnScore}`
      break
    case 'GameOver':
      message = isYou ? 'Вы победили!' : 'Соперник победил'
      break
  }

  return { ...table, message, [key]: { total: event.totalScore, turn: event.turnScore, dice } }
}

/** How long to look at the table after the event, ms */
export function getPause(table: Table, event: GameEvent): number {
  const isYou = event.playerId === table.youId
  switch (event.type) {
    case 'DiceRolled':
      return isYou ? 900 : 3000
    case 'DiceSelected':
      return isYou ? 550 : 2000
    case 'TurnFailed':
      return isYou ? 1800 : 3600
    case 'TurnStopped':
      return isYou ? 1100 : 2200
    default:
      return 0
  }
}

/**
 * Brings the table to the state of the server when the events are not known: after a reload or a lost answer.
 * Dice of the saved table stay if they match the state
 */
export function restoreTable(state: PlayState, saved: Table | null): Table {
  const table = saved?.gameId === state.gameId ? saved : createTable(state)
  let { dice } = table.you

  if (state.expectedAction === 'SelectDice') {
    const loose = dice.filter(isLoose).map((die) => die.value)
    if (!isSameDice(loose, state.currentRoll)) dice = throwDice(hideAll(dice), state.currentRoll)
  } else if (state.expectedAction === 'Decide') {
    const loose = dice.filter(isLoose).length
    // After six dice set aside all of them are thrown again
    if ((loose || DICE_COUNT) !== state.you.remainingDice) dice = hideAll(dice)
  }

  return settle({ ...table, you: { ...table.you, dice } }, state)
}

const hideAll = (dice: Die[]) => dice.map((die) => ({ ...die, held: null, selected: false, hidden: true }))

/** Takes the scores and the message from the state, when nothing more is going to happen by itself */
export function settle(table: Table, state: PlayState): Table {
  return {
    ...table,
    you: { ...table.you, total: state.you.totalScore, turn: state.you.turnScore },
    opponent: { ...table.opponent, total: state.opponent.totalScore, turn: state.opponent.turnScore },
    message: getMessage(state),
  }
}

function getMessage(state: PlayState): string {
  if (state.isGameOver) {
    if (!state.winnerId) return 'Партия остановлена'
    return state.winnerId === state.you.playerId ? 'Вы победили!' : 'Соперник победил'
  }
  switch (state.expectedAction) {
    case 'SelectDice':
      return 'Ваш ход'
    case 'Decide':
      return 'Бросить ещё или забрать очки?'
    default:
      return 'Соперник не отвечает'
  }
}

export function isSameDice(a: number[], b: number[]): boolean {
  return a.length === b.length && a.toSorted().join() === b.toSorted().join()
}
