import { useCallback, useEffect, useRef, useState } from 'react'
import * as api from './api'
import { applyEvent, createTable, getFrames, isLoose, isSameDice, restoreTable, settle, type Table } from './table'

const TABLE_KEY = 'zonk.table'

function loadTable(): Table | null {
  try {
    return JSON.parse(localStorage.getItem(TABLE_KEY) ?? 'null') as Table | null
  } catch {
    return null
  }
}

const sleep = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms))

/** Thrown inside a run when another one has replaced it */
class Replaced extends Error {}

function getWinner(state: api.PlayState | null): 'you' | 'opponent' | null {
  if (!state?.winnerId) return null
  return state.winnerId === state.you.playerId ? 'you' : 'opponent'
}

/** The game on the server and the table that shows it */
export function useGame() {
  const [isLoggedIn, setLoggedIn] = useState(api.hasToken)
  const [isChoosing, setChoosing] = useState(false)
  const [isBusy, setBusy] = useState(false)
  const [state, setState] = useState<api.PlayState | null>(null)
  const [table, setTable] = useState<Table | null>(null)

  const tableRef = useRef<Table | null>(null)
  const runId = useRef(0)

  const putTable = useCallback((next: Table | null) => {
    tableRef.current = next
    setTable(next)
  }, [])

  const say = useCallback(
    (message: string) => tableRef.current && putTable({ ...tableRef.current, message }),
    [putTable],
  )

  const logOut = useCallback(() => {
    runId.current++
    api.forgetToken()
    setBusy(false)
    setChoosing(false)
    setState(null)
    putTable(null)
    setLoggedIn(false)
  }, [putTable])

  /** Shows the events one by one. The last table is saved at once, a reload skips the rest of the show */
  const show = useCallback(
    async (next: api.PlayState, check: () => void) => {
      const before = tableRef.current?.gameId === next.gameId ? tableRef.current : createTable(next)
      localStorage.setItem(TABLE_KEY, JSON.stringify(settle(next.events.reduce(applyEvent, before), next)))

      let current = before
      for (const event of next.events) {
        for (const frame of getFrames(current, event)) {
          current = frame.table
          if (!frame.pause) continue
          putTable(current)
          await sleep(frame.pause)
          check()
        }
      }
      putTable(current)
    },
    [putTable],
  )

  const restore = useCallback(
    (next: api.PlayState, saved: Table | null) => {
      const restored = restoreTable(next, saved)
      localStorage.setItem(TABLE_KEY, JSON.stringify(restored))
      putTable(restored)
      setState(next)
    },
    [putTable],
  )

  /** Makes the requests of one action in order and shows every answer */
  const run = useCallback(
    async (...requests: (() => Promise<api.PlayState>)[]) => {
      const id = ++runId.current
      const check = () => {
        if (id !== runId.current) throw new Replaced()
      }

      setBusy(true)
      try {
        for (const [i, request] of requests.entries()) {
          const next = await request()
          check()
          await show(next, check)
          setState(next)
          if (i === requests.length - 1 && tableRef.current) putTable(settle(tableRef.current, next))
        }
      } catch (error) {
        if (id !== runId.current) return
        if (!(error instanceof api.ApiError)) throw error
        if (error.status === 401) return logOut()

        // The answer could be lost after the server made the move, so ask what the game looks like now
        const gameId = tableRef.current?.gameId
        const actual = gameId ? await api.getState(gameId).catch(() => null) : null
        if (id !== runId.current) return
        if (actual) restore(actual, tableRef.current)
        // After a lost answer the restored table shows what to do next
        const isRefused = error.status >= 400 && error.status < 500
        if (!actual || isRefused) say(error.message)
      } finally {
        if (id === runId.current) setBusy(false)
      }
    },
    [logOut, putTable, restore, say, show],
  )

  // Return to the game after a reload or a new login
  useEffect(() => {
    if (!isLoggedIn) return
    const saved = loadTable()
    if (!saved) {
      setChoosing(true)
      return
    }

    const id = ++runId.current
    setBusy(true)
    api.getState(saved.gameId).then(
      (next) => {
        if (id !== runId.current) return
        restore(next, saved)
        setBusy(false)
        if (next.expectedAction === 'None' && !next.isGameOver) void run(() => api.resume(next.gameId))
      },
      (error: unknown) => {
        if (id !== runId.current) return
        setBusy(false)
        if (error instanceof api.ApiError && error.status === 401) return logOut()
        // Another user or the game is no longer kept
        if (error instanceof api.ApiError && error.status === 404) {
          localStorage.removeItem(TABLE_KEY)
          setChoosing(true)
          return
        }
        putTable({ ...saved, message: 'Сервер не отвечает' })
      },
    )
  }, [isLoggedIn, logOut, putTable, restore, run])

  const selected = table?.you.dice.filter((die) => die.selected).map((die) => die.value) ?? []
  const isSelectionValid = state?.availableCombinations.some((dice) => isSameDice(dice, selected)) ?? false
  const canSelect = !isBusy && state?.expectedAction === 'SelectDice'
  const canAct = (canSelect && isSelectionValid) || (!isBusy && state?.expectedAction === 'Decide')

  /** Sets the selected dice aside, then throws the rest or takes the points */
  const act = (shouldContinue: boolean) => {
    if (!state || isBusy) return
    const decide = () => api.decide(state.gameId, shouldContinue)
    if (canAct) {
      void (state.expectedAction === 'Decide'
        ? run(decide)
        : run(() => api.selectDice(state.gameId, selected), decide))
    }
  }

  const toggle = (place: number) => {
    const current = tableRef.current
    if (!canSelect || !current || !isLoose(current.you.dice[place])) return
    const dice = current.you.dice.map((die, i) => (i === place ? { ...die, selected: !die.selected } : die))
    putTable({ ...current, message: '', you: { ...current.you, dice } })
  }

  /** Errors go to the dialog, because there may be no table yet */
  const start = async (difficulty: number, target: number) => {
    let next: api.PlayState
    try {
      next = await api.newGame(difficulty, target)
    } catch (error) {
      if (error instanceof api.ApiError && error.status === 401) return logOut()
      throw error
    }
    setState(null)
    putTable(createTable(next))
    setChoosing(false)
    void run(async () => next)
  }

  return {
    isLoggedIn,
    isChoosing,
    isBusy,
    isOver: state?.isGameOver ?? false,
    winner: getWinner(state),
    /** The move of the opponent was interrupted, or the game did not load */
    isStalled: !isBusy && table !== null && (!state || (state.expectedAction === 'None' && !state.isGameOver)),
    table,
    canSelect,
    canAct,
    act,
    toggle,
    start,
    retry: () => {
      if (!table) return
      say('Ходит соперник')
      void run(() => api.resume(table.gameId))
    },
    openChoice: () => setChoosing(true),
    closeChoice: () => setChoosing(false),
    enter: () => setLoggedIn(true),
    logOut,
  }
}
