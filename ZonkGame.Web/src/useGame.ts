import { useCallback, useEffect, useRef, useState } from 'react'
import * as api from './api'
import { applyEvent, createTable, getFrames, getMessage, isLoose, isSameDice, restoreTable, settle, type Table } from './table'

const TABLE_KEY = 'zonk.table'
const INVITE_PARAM = 'invite'

function loadTable(): Table | null {
  try {
    return JSON.parse(localStorage.getItem(TABLE_KEY) ?? 'null') as Table | null
  } catch {
    return null
  }
}

/** The invitation stays in the address until the game starts, so a reload or a login does not lose it */
const getInviteId = () => new URLSearchParams(location.search).get(INVITE_PARAM)
const getInvitePath = (inviteId: string | null) =>
  inviteId ? `${location.pathname}?${INVITE_PARAM}=${inviteId}` : location.pathname
const putInviteId = (inviteId: string | null) => history.replaceState(null, '', getInvitePath(inviteId))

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
  const [invite, setInvite] = useState<api.Invite | null>(null)
  /** Why the invitation did not work */
  const [notice, setNotice] = useState('')
  /** Changes after a failed request to ask again */
  const [failures, setFailures] = useState(0)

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
    setInvite(null)
    setNotice('')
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
      putTable({ ...current, eventCount: next.eventCount })
    },
    [putTable],
  )

  /** Shows the state at once, with the events that the saved table does not have yet */
  const restore = useCallback(
    (next: api.PlayState, saved: Table | null) => {
      const known = saved?.gameId === next.gameId ? next.events.reduce(applyEvent, saved) : null
      const restored = restoreTable(next, known)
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
        const shown = tableRef.current
        const actual = shown ? await api.getState(shown.gameId, shown.eventCount).catch(() => null) : null
        if (id !== runId.current) return
        if (actual) restore(actual, tableRef.current)
        // After a lost answer the restored table shows what to do next
        const isRefused = error.status >= 400 && error.status < 500
        if (!actual || (isRefused && !actual.isGameOver)) say(error.message)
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
    api.getState(saved.gameId, saved.eventCount).then(
      (next) => {
        if (id !== runId.current) return
        restore(next, saved)
        setBusy(false)
        if (next.expectedAction === 'None' && !next.isGameOver && !next.isOpponentPerson)
          void run(() => api.resume(next.gameId))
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

  /** Puts the game that has just started on the table and shows the throw for the first move */
  const open = useCallback(
    (next: api.PlayState) => {
      putInviteId(null)
      setInvite(null)
      setNotice('')
      setChoosing(false)
      setState(null)
      putTable(createTable(next))
      void run(async () => next)
    },
    [putTable, run],
  )

  const openInvite = useCallback(
    async (next: api.Invite) => {
      if (next.gameId) return open(await api.getState(next.gameId, 0))
      if (next.isAccepted) throw new api.ApiError(409, 'По этому приглашению уже играют')
      setInvite(next)
    },
    [open],
  )

  const refuseInvite = useCallback(
    (error: unknown) => {
      if (!(error instanceof api.ApiError)) throw error
      if (error.status === 401) return logOut()
      if (error.status >= 400 && error.status < 500) putInviteId(null)
      setInvite(null)
      setNotice(error.message)
      setChoosing(true)
    },
    [logOut],
  )

  // The page was opened by the link of an invitation
  useEffect(() => {
    const inviteId = getInviteId()
    if (!isLoggedIn || !inviteId) return
    let isActive = true
    api
      .getInvite(inviteId)
      .then((next) => (isActive ? openInvite(next) : undefined))
      .catch((error: unknown) => {
        if (isActive) refuseInvite(error)
      })
    return () => {
      isActive = false
    }
  }, [isLoggedIn, openInvite, refuseInvite])

  // Wait until the invitation is accepted
  useEffect(() => {
    if (!isLoggedIn || !invite?.isYours) return
    let isActive = true
    const timer = setTimeout(() => {
      api
        .getInvite(invite.inviteId)
        .then((next) => (isActive ? openInvite(next) : undefined))
        .catch((error: unknown) => {
          if (!isActive) return
          if (error instanceof api.ApiError && (error.status === 0 || error.status >= 500)) setFailures((n) => n + 1)
          else refuseInvite(error)
        })
    }, 1500)
    return () => {
      isActive = false
      clearTimeout(timer)
    }
  }, [isLoggedIn, invite, failures, openInvite, refuseInvite])

  // Ask what the other person has done. In your own turn they can only leave or give up, so ask rarely
  const isWatching = isLoggedIn && !isBusy && state !== null && state.isOpponentPerson && !state.isGameOver
  useEffect(() => {
    if (!isWatching) return
    const isWaiting = state.expectedAction === 'None'
    let isActive = true
    const timer = setTimeout(
      () => {
        api.getState(state.gameId, tableRef.current?.eventCount).then(
          (next) => {
            if (!isActive) return
            if (next.events.length) return void run(async () => next)
            setState(next)
            if (isWaiting) say(getMessage(next, false))
          },
          (error: unknown) => {
            if (!isActive || !(error instanceof api.ApiError)) return
            if (error.status === 401) return logOut()
            if (isWaiting) say(error.message)
            if (error.status !== 404) setFailures((n) => n + 1)
          },
        )
      },
      isWaiting ? 1000 : 3000,
    )
    return () => {
      isActive = false
      clearTimeout(timer)
    }
  }, [isWatching, state, failures, run, say, logOut])

  // The player may look at another tab while the opponent thinks
  const isYourTurn = isWatching && state.expectedAction !== 'None'
  useEffect(() => {
    if (!isYourTurn) return
    const { title } = document
    document.title = `Ваш ход · ${title}`
    return () => {
      document.title = title
    }
  }, [isYourTurn])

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

  const isAgainstPerson = state !== null && state.isOpponentPerson && !state.isGameOver

  /** Another person must not wait for the one who has left for a new game */
  const leave = async () => {
    if (!isAgainstPerson) return
    runId.current++
    setBusy(false)
    const over = await api.surrender(state.gameId).catch(() => null)
    if (over) restore({ ...over, events: [] }, tableRef.current)
  }

  /** Errors go to the dialog, because there may be no table yet */
  const orLogOut = async (action: () => Promise<void>) => {
    try {
      await action()
    } catch (error) {
      if (error instanceof api.ApiError && error.status === 401) return logOut()
      throw error
    }
  }

  const start = (difficulty: number, target: number) =>
    orLogOut(async () => {
      const next = await api.newGame(difficulty, target)
      await leave()
      open(next)
    })

  const sendInvite = (target: number) =>
    orLogOut(async () => {
      const next = await api.createInvite(target)
      await leave()
      putInviteId(next.inviteId)
      setNotice('')
      setInvite(next)
    })

  const acceptInvite = (inviteId: string) =>
    orLogOut(async () => {
      const next = await api.acceptInvite(inviteId)
      await leave()
      open(next)
    })

  /** Takes your own invitation back or declines the one you received */
  const closeInvite = () =>
    orLogOut(async () => {
      if (invite?.isYours) {
        const last = await api.cancelInvite(invite.inviteId)
        // Somebody has just accepted it
        if (last.gameId) return openInvite(last)
      }
      putInviteId(null)
      setInvite(null)
      if (!tableRef.current) setChoosing(true)
    })

  return {
    isLoggedIn,
    isChoosing,
    isBusy,
    isOver: state?.isGameOver ?? false,
    winner: getWinner(state),
    /** The move of the opponent was interrupted, or the game did not load */
    isStalled: !isBusy && table !== null && (!state || (state.expectedAction === 'None' && !state.isGameOver && !state.isOpponentPerson)),
    table,
    invite,
    inviteLink: invite && location.origin + getInvitePath(invite.inviteId),
    notice,
    isAgainstPerson,
    canSelect,
    canAct,
    act,
    toggle,
    start,
    sendInvite,
    acceptInvite,
    closeInvite,
    surrender: async () => {
      await leave()
      setChoosing(false)
    },
    retry: () => {
      if (!table) return
      say('Ходит соперник')
      void run(async () => {
        const next = await api.getState(table.gameId, table.eventCount)
        const isStuck = next.expectedAction === 'None' && !next.isGameOver && !next.isOpponentPerson
        return isStuck && !next.events.length ? api.resume(table.gameId) : next
      })
    },
    openChoice: () => {
      setNotice('')
      setChoosing(true)
    },
    closeChoice: () => setChoosing(false),
    enter: () => setLoggedIn(true),
    logOut,
  }
}
