import type { GameEvent, PlayState } from './api'
import { calculateScore } from './score'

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
  /** The points of the turn have just been lost, the turn has not passed yet */
  isLost: boolean
  dice: Die[]
}

/** What the player sees, changes event by event */
export interface Table {
  gameId: string
  youId: string
  target: number
  isOpponentPerson: boolean
  /** How many events of the game are already on the table */
  eventCount: number
  hasOpponentSurrendered: boolean
  you: Side
  opponent: Side
  /** Only what the opponent does, the throw for the first move and failures: your own turn has no text */
  message: string
  /** Sums of the throw for the first move, until the first turn starts */
  firstMove: { you?: number; opponent?: number } | null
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
    isOpponentPerson: state.isOpponentPerson,
    eventCount: 0,
    hasOpponentSurrendered: false,
    you: { total: 0, turn: 0, isLost: false, dice: createDice() },
    opponent: { total: 0, turn: 0, isLost: false, dice: createDice() },
    message: '',
    firstMove: null,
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

/** The server tells only the result, so show what the opponent chose before the dice are set aside */
function selectForOpponent(table: Table, values: number[]): Table {
  const rest = [...values]
  const dice = table.opponent.dice.map((die) => {
    const i = isLoose(die) ? rest.indexOf(die.value) : -1
    if (i >= 0) rest.splice(i, 1)
    return { ...die, selected: i >= 0 }
  })
  return { ...table, opponent: { ...table.opponent, dice } }
}

/** Points for the selected dice */
export const getSelectedScore = (side: Side) =>
  calculateScore(side.dice.filter((die) => die.selected).map((die) => die.value))

export function applyEvent(table: Table, event: GameEvent): Table {
  const isYou = event.playerId === table.youId
  const key = isYou ? 'you' : 'opponent'
  let { firstMove } = table
  const before = table[key]
  let { dice } = before
  let { message } = table
  const otherKey = isYou ? 'opponent' : 'you'
  let other = table[otherKey]
  let { hasOpponentSurrendered } = table

  switch (event.type) {
    case 'OpeningRolled': {
      const sum = event.dice.reduce((a, b) => a + b, 0)
      // Both sums are known, so this is another throw after a tie
      const isNew = !firstMove || (firstMove.you !== undefined && firstMove.opponent !== undefined)
      // Only these three dice are on the half of the player
      if (!firstMove) other = { ...other, dice: hideAll(other.dice) }
      firstMove = { ...(isNew ? {} : firstMove), [key]: sum }
      dice = throwDice(hideAll(dice), event.dice)
      message = getFirstMoveMessage(firstMove)
      break
    }
    case 'FirstPlayerChosen':
      message = isYou ? 'Первый ход ваш' : 'Первый ход за соперником'
      break
    case 'DiceRolled':
      // The dice thrown for the first move are no longer needed
      if (firstMove) other = { ...other, dice: hideAll(other.dice) }
      firstMove = null
      dice = throwDice(dice, event.dice)
      message = isYou ? '' : 'Ходит соперник'
      break
    case 'DiceSelected':
      dice = setAside(dice, event.dice)
      if (!isYou) message = `Соперник отложил ${event.dice.toSorted().join(', ')}: +${calculateScore(event.dice)}`
      break
    case 'TurnFailed':
      message = isYou ? '' : 'У соперника зонк'
      break
    case 'TurnStopped':
      message = isYou ? '' : `Соперник закончил ход: +${event.turnScore}`
      break
    case 'Surrendered':
      hasOpponentSurrendered = !isYou
      break
    case 'GameOver':
      message = getEndMessage(isYou, hasOpponentSurrendered)
      break
  }

  const isLost = event.type === 'TurnFailed'
  const side: Side = {
    total: event.totalScore,
    // Show the lost points until the turn passes
    turn: isLost ? before.turn : event.turnScore,
    isLost,
    dice,
  }
  return { ...table, message, firstMove, hasOpponentSurrendered, [otherKey]: other, [key]: side }
}

function getEndMessage(isYourWin: boolean, hasOpponentSurrendered: boolean): string {
  if (!isYourWin) return 'Соперник победил'
  return hasOpponentSurrendered ? 'Соперник сдался, победа ваша' : ''
}

function getFirstMoveMessage({ you, opponent }: { you?: number; opponent?: number }): string {
  const parts = [you !== undefined && `вы ${you}`, opponent !== undefined && `соперник ${opponent}`].filter(Boolean)
  return `Кто ходит первым: ${parts.join(', ')}${you === opponent ? '. Ещё раз!' : ''}`
}

/** A table to look at for some time, ms */
export interface Frame {
  table: Table
  pause: number
}

/** What to show for the event, the last frame is the table after it */
export function getFrames(table: Table, event: GameEvent): Frame[] {
  const next = applyEvent(table, event)
  const frames = [{ table: next, pause: getPause(next, event) }]
  if (event.type === 'DiceSelected' && event.playerId !== table.youId)
    frames.unshift({ table: selectForOpponent(table, event.dice), pause: table.isOpponentPerson ? 600 : 1200 })
  return frames
}

/**
 * How long to look at the table after the event, ms.
 * The AI moves at once and needs longer pauses, a person has already spent time on the move
 */
function getPause(table: Table, event: GameEvent): number {
  const isYou = event.playerId === table.youId || table.isOpponentPerson
  switch (event.type) {
    case 'OpeningRolled':
      return 1600
    case 'FirstPlayerChosen':
      return 1800
    case 'DiceRolled':
      return isYou ? 900 : 1800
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
  let { opponent } = table

  if (state.expectedAction === 'SelectDice') {
    const loose = dice.filter(isLoose).map((die) => die.value)
    if (!isSameDice(loose, state.currentRoll)) dice = throwDice(hideAll(dice), state.currentRoll)
  } else if (state.expectedAction === 'Decide') {
    const loose = dice.filter(isLoose).length
    // After six dice set aside all of them are thrown again
    if ((loose || DICE_COUNT) !== state.you.remainingDice) dice = hideAll(dice)
  } else if (state.isOpponentPerson && !state.isGameOver && state.currentRoll.length === state.opponent.remainingDice) {
    // The opponent is choosing from the roll
    const loose = opponent.dice.filter(isLoose).map((die) => die.value)
    if (!isSameDice(loose, state.currentRoll))
      opponent = { ...opponent, dice: throwDice(hideAll(opponent.dice), state.currentRoll) }
  }

  return settle({ ...table, opponent, you: { ...table.you, dice } }, state)
}

const hideAll = (dice: Die[]) => dice.map((die) => ({ ...die, held: null, selected: false, hidden: true }))

/** Takes the scores and the message from the state, when nothing more is going to happen by itself */
export function settle(table: Table, state: PlayState): Table {
  return {
    ...table,
    isOpponentPerson: state.isOpponentPerson,
    eventCount: state.eventCount,
    firstMove: null,
    you: { ...table.you, total: state.you.totalScore, turn: state.you.turnScore, isLost: false },
    opponent: {
      ...table.opponent,
      total: state.opponent.totalScore,
      turn: state.opponent.turnScore,
      isLost: false,
    },
    message: getMessage(state, table.hasOpponentSurrendered),
  }
}

/** What to say when nothing is moving on the table */
export function getMessage(state: PlayState, hasOpponentSurrendered: boolean): string {
  if (state.isGameOver) {
    if (!state.winnerId) return 'Партия остановлена'
    return getEndMessage(state.winnerId === state.you.playerId, hasOpponentSurrendered)
  }
  if (state.expectedAction !== 'None') return ''
  if (!state.isOpponentPerson) return 'Соперник не отвечает'
  return state.isOpponentOnline ? 'Ходит соперник' : 'Соперник отошёл, ждём его хода'
}

export function isSameDice(a: number[], b: number[]): boolean {
  return a.length === b.length && a.toSorted().join() === b.toSorted().join()
}
