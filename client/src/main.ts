import { createApp } from 'vue'
import App from './App.vue'
import './style.css'
import { inShell } from './shell'

if (inShell) document.documentElement.classList.add('shell')

createApp(App).mount('#app')
