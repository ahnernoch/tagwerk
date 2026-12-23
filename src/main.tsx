import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import App from './App.tsx'
import Widget from './Widget.tsx'

const isWidget = location.hash === '#widget'
if (isWidget) document.documentElement.classList.add('is-widget')

createRoot(document.getElementById('root')!).render(<StrictMode>{isWidget ? <Widget /> : <App />}</StrictMode>)
