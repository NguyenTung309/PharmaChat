import { createContext, useContext, useMemo, useRef, type ReactNode } from 'react'

type LeaveAction = (action: () => void) => void
const LeaveActionContext = createContext<{ confirm: LeaveAction; handler: { current: LeaveAction | null } } | null>(null)

export function LeaveActionProvider({ children }: { children: ReactNode }) {
  const handler = useRef<LeaveAction | null>(null)
  const value = useMemo(() => ({ handler, confirm: (action: () => void) => handler.current ? handler.current(action) : action() }), [])
  return <LeaveActionContext.Provider value={value}>{children}</LeaveActionContext.Provider>
}

export const useLeaveAction = () => useContext(LeaveActionContext)!
