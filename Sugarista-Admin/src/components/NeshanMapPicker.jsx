import { useEffect, useRef, useState } from 'react'
import LocalLeaflet from 'leaflet'
import 'leaflet/dist/leaflet.css'
import './NeshanMapPicker.css'

const TEHRAN_DEFAULT = [35.7219, 51.3347]

let neshanSdkPromise = null

function loadNeshanLeafletSdk() {
  if (typeof window === 'undefined') return Promise.resolve(null)
  if (window.__sgNeshanSdkReady && window.L) return Promise.resolve(window.L)
  if (neshanSdkPromise) return neshanSdkPromise

  neshanSdkPromise = new Promise((resolve) => {
    const cssId = 'sg-neshan-leaflet-css'
    if (!document.getElementById(cssId)) {
      const link = document.createElement('link')
      link.id = cssId
      link.rel = 'stylesheet'
      link.href = 'https://static.neshan.org/sdk/leaflet/v1.9.4/neshan-sdk/v1.0.8/index.css'
      document.head.appendChild(link)
    }

    const script = document.createElement('script')
    script.src = 'https://static.neshan.org/sdk/leaflet/v1.9.4/neshan-sdk/v1.0.8/index.js'
    script.async = true
    const timeout = window.setTimeout(() => resolve(null), 5000)
    script.onload = () => {
      window.clearTimeout(timeout)
      if (window.L) {
        window.__sgNeshanSdkReady = true
        resolve(window.L)
      } else {
        resolve(null)
      }
    }
    script.onerror = () => {
      window.clearTimeout(timeout)
      resolve(null)
    }
    document.head.appendChild(script)
  })

  return neshanSdkPromise
}

function makePinIcon(L, color = '#0ea5e9', label = '') {
  return L.divIcon({
    className: 'sg-map-pin-wrap',
    html: `<div class="sg-map-pin" style="--pin-color:${color}"><span></span>${label ? `<em>${label}</em>` : ''}</div>`,
    iconSize: [28, 36],
    iconAnchor: [14, 34],
  })
}

/**
 * Reusable interactive Neshan / Leaflet map component for Admin.
 * Modes:
 * - pin: draggable/clickable pin + optional Persian search & reverse geocode
 * - radius: displays cafe pin + live delivery radius circle (km)
 * - polygon: click map vertices to draw custom Tehran delivery zone polygons
 */
export function NeshanMapPicker({
  webMapKey = '',
  latitude = null,
  longitude = null,
  onSelectLocation,
  radiusKm = null,
  cafeCenter = null,
  polygonPoints = null,
  onPolygonChange,
  mode = 'pin', // 'pin' | 'radius' | 'polygon'
  height = 300,
  showSearch = false,
  apiRequest,
  token,
  onReverseAddress,
}) {
  const containerRef = useRef(null)
  const mapRef = useRef(null)
  const leafletRef = useRef(null)
  const pinMarkerRef = useRef(null)
  const radiusCircleRef = useRef(null)
  const polygonLayerRef = useRef(null)
  const vertexMarkersRef = useRef([])

  const [usingNeshan, setUsingNeshan] = useState(false)
  const [searchTerm, setSearchTerm] = useState('')
  const [searchResults, setSearchResults] = useState([])
  const [searching, setSearching] = useState(false)
  const [reversing, setReversing] = useState(false)

  const onSelectRef = useRef(onSelectLocation)
  const onReverseRef = useRef(onReverseAddress)
  const onPolygonRef = useRef(onPolygonChange)
  const polygonPointsRef = useRef(polygonPoints)
  onSelectRef.current = onSelectLocation
  onReverseRef.current = onReverseAddress
  onPolygonRef.current = onPolygonChange
  polygonPointsRef.current = polygonPoints

  const triggerReverse = async (lat, lng) => {
    if (!apiRequest || !onReverseRef.current) return
    setReversing(true)
    try {
      const rev = await apiRequest(`/locations/reverse?lat=${lat}&lng=${lng}`, { token })
      if (rev) onReverseRef.current(rev)
    } catch {
      // Non-fatal: manual address entry remains available
    } finally {
      setReversing(false)
    }
  }

  // Initialize map instance
  useEffect(() => {
    let cancelled = false
    const el = containerRef.current
    if (!el) return undefined

    const initCenter =
      latitude != null && longitude != null
        ? [Number(latitude), Number(longitude)]
        : cafeCenter?.lat != null && cafeCenter?.lng != null
          ? [Number(cafeCenter.lat), Number(cafeCenter.lng)]
          : TEHRAN_DEFAULT

    async function mountMap() {
      let L = LocalLeaflet
      let map = null
      let neshanActive = false

      if (webMapKey && webMapKey.trim()) {
        const NeshanL = await loadNeshanLeafletSdk()
        if (!cancelled && NeshanL) {
          try {
            const isDark = document.documentElement.getAttribute('data-theme') === 'dark'
            map = new NeshanL.Map(el, {
              key: webMapKey.trim(),
              maptype: isDark ? 'standard-night' : 'dreamy',
              poi: true,
              traffic: false,
              center: initCenter,
              zoom: mode === 'radius' ? 12 : 14,
            })
            L = NeshanL
            neshanActive = true
          } catch {
            map = null
          }
        }
      }

      if (cancelled) {
        map?.remove()
        return
      }

      if (!map) {
        map = LocalLeaflet.map(el, {
          center: initCenter,
          zoom: mode === 'radius' ? 12 : 14,
          zoomControl: true,
        })
        LocalLeaflet.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
          maxZoom: 19,
          attribution: '&copy; OpenStreetMap',
        }).addTo(map)
        L = LocalLeaflet
        neshanActive = false
      }

      leafletRef.current = L
      mapRef.current = map
      setUsingNeshan(neshanActive)

      if (mode === 'pin') {
        map.on('click', (e) => {
          const lat = Number(e.latlng.lat.toFixed(6))
          const lng = Number(e.latlng.lng.toFixed(6))
          onSelectRef.current?.(lat, lng)
          triggerReverse(lat, lng)
        })
      } else if (mode === 'polygon') {
        map.on('click', (e) => {
          const lat = Number(e.latlng.lat.toFixed(6))
          const lng = Number(e.latlng.lng.toFixed(6))
          const current = Array.isArray(polygonPointsRef.current) ? polygonPointsRef.current : []
          onPolygonRef.current?.([...current, { lat, lng }])
        })
      }

      // Trigger layout resize once visible
      window.setTimeout(() => {
        if (!cancelled) map.invalidateSize()
      }, 150)
    }

    mountMap()

    return () => {
      cancelled = true
      if (mapRef.current) {
        mapRef.current.remove()
        mapRef.current = null
      }
      pinMarkerRef.current = null
      radiusCircleRef.current = null
      polygonLayerRef.current = null
      vertexMarkersRef.current = []
    }
    // Re-init only when webMapKey or mode changes
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [webMapKey, mode])

  // Sync pin marker & radius circle when coordinates or radiusKm change
  useEffect(() => {
    const map = mapRef.current
    const L = leafletRef.current
    if (!map || !L) return

    const pinLat = mode === 'radius' ? cafeCenter?.lat : latitude
    const pinLng = mode === 'radius' ? cafeCenter?.lng : longitude

    if (pinLat != null && pinLng != null && Number.isFinite(Number(pinLat)) && Number.isFinite(Number(pinLng))) {
      const latLng = [Number(pinLat), Number(pinLng)]
      if (!pinMarkerRef.current) {
        const marker = L.marker(latLng, {
          draggable: mode === 'pin',
          icon: makePinIcon(L, mode === 'radius' ? '#aa3171' : '#0ea5e9', mode === 'radius' ? 'کافه' : ''),
        }).addTo(map)

        if (mode === 'pin') {
          marker.on('dragend', () => {
            const pos = marker.getLatLng()
            const lat = Number(pos.lat.toFixed(6))
            const lng = Number(pos.lng.toFixed(6))
            onSelectRef.current?.(lat, lng)
            triggerReverse(lat, lng)
          })
        }
        pinMarkerRef.current = marker
      } else {
        pinMarkerRef.current.setLatLng(latLng)
      }

      if (radiusKm != null && Number(radiusKm) > 0) {
        const meters = Number(radiusKm) * 1000
        if (!radiusCircleRef.current) {
          radiusCircleRef.current = L.circle(latLng, {
            radius: meters,
            color: '#0ea5e9',
            fillColor: '#0ea5e9',
            fillOpacity: 0.14,
            weight: 2,
          }).addTo(map)
        } else {
          radiusCircleRef.current.setLatLng(latLng)
          radiusCircleRef.current.setRadius(meters)
        }
        try {
          map.fitBounds(radiusCircleRef.current.getBounds(), { padding: [24, 24], maxZoom: 14 })
        } catch {
          map.setView(latLng, 13)
        }
      } else if (radiusCircleRef.current) {
        radiusCircleRef.current.remove()
        radiusCircleRef.current = null
      }
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [latitude, longitude, cafeCenter?.lat, cafeCenter?.lng, radiusKm, mode, usingNeshan])

  // Sync polygon vertices in polygon mode
  useEffect(() => {
    const map = mapRef.current
    const L = leafletRef.current
    if (!map || !L || mode !== 'polygon') return

    if (polygonLayerRef.current) {
      polygonLayerRef.current.remove()
      polygonLayerRef.current = null
    }
    vertexMarkersRef.current.forEach((m) => m.remove())
    vertexMarkersRef.current = []

    const pts = Array.isArray(polygonPoints) ? polygonPoints : []
    if (pts.length >= 3) {
      polygonLayerRef.current = L.polygon(
        pts.map((p) => [p.lat, p.lng]),
        {
          color: '#aa3171',
          fillColor: '#aa3171',
          fillOpacity: 0.18,
          weight: 2,
        },
      ).addTo(map)
    } else if (pts.length === 2) {
      polygonLayerRef.current = L.polyline(
        pts.map((p) => [p.lat, p.lng]),
        { color: '#aa3171', weight: 2, dashArray: '5,5' },
      ).addTo(map)
    }

    pts.forEach((p, idx) => {
      const m = L.circleMarker([p.lat, p.lng], {
        radius: 5,
        color: '#aa3171',
        fillColor: '#ffffff',
        fillOpacity: 1,
        weight: 2,
      })
        .bindTooltip(`نقطه ${idx + 1}`)
        .addTo(map)
      vertexMarkersRef.current.push(m)
    })
  }, [polygonPoints, mode, usingNeshan])

  async function handleSearch(e) {
    e?.preventDefault()
    if (!apiRequest || searchTerm.trim().length < 2) return
    setSearching(true)
    try {
      const centerLat = latitude ?? cafeCenter?.lat ?? TEHRAN_DEFAULT[0]
      const centerLng = longitude ?? cafeCenter?.lng ?? TEHRAN_DEFAULT[1]
      const items = await apiRequest(
        `/locations/search?term=${encodeURIComponent(searchTerm.trim())}&lat=${centerLat}&lng=${centerLng}`,
        { token },
      )
      setSearchResults(Array.isArray(items) ? items : [])
    } catch {
      setSearchResults([])
    } finally {
      setSearching(false)
    }
  }

  function pickSearchResult(item) {
    const lat = Number(Number(item.lat).toFixed(6))
    const lng = Number(Number(item.lng).toFixed(6))
    setSearchResults([])
    setSearchTerm(item.title || item.address || '')
    mapRef.current?.setView([lat, lng], 16)
    onSelectRef.current?.(lat, lng)
    triggerReverse(lat, lng)
  }

  function handleLocateMe() {
    if (!navigator.geolocation) return
    navigator.geolocation.getCurrentPosition(
      (pos) => {
        const lat = Number(pos.coords.latitude.toFixed(6))
        const lng = Number(pos.coords.longitude.toFixed(6))
        mapRef.current?.setView([lat, lng], 16)
        onSelectRef.current?.(lat, lng)
        triggerReverse(lat, lng)
      },
      () => {},
      { enableHighAccuracy: true, timeout: 8000 },
    )
  }

  return (
    <div className="sg-map-picker">
      {showSearch ? (
        <div className="sg-map-toolbar">
          <div className="sg-map-search-box">
            <input
              type="text"
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  e.preventDefault()
                  handleSearch()
                }
              }}
              placeholder="جستجوی محله، خیابان یا میدان در تهران (مثلاً یوسف‌آباد، میدان ونک)…"
            />
            <button type="button" className="ghost-button" onClick={handleSearch} disabled={searching}>
              {searching ? '…' : 'جستجو'}
            </button>
          </div>
          {mode === 'pin' ? (
            <button type="button" className="ghost-button sg-map-gps-btn" onClick={handleLocateMe}>
              📍 موقعیت فعلی من
            </button>
          ) : null}
        </div>
      ) : null}

      {searchResults.length > 0 ? (
        <ul className="sg-map-search-results">
          {searchResults.map((item, idx) => (
            <li key={`${item.lat}-${item.lng}-${idx}`}>
              <button type="button" onClick={() => pickSearchResult(item)}>
                <strong>{item.title}</strong>
                <span>{item.address || item.neighbourhood || item.region}</span>
              </button>
            </li>
          ))}
        </ul>
      ) : null}

      <div className="sg-map-canvas-shell" style={{ height }}>
        <div ref={containerRef} className="sg-map-canvas" />
        <div className="sg-map-badge">
          {usingNeshan ? 'نقشه نشان' : 'نقشه تعاملی'}
          {reversing ? ' · دریافت آدرس…' : ''}
        </div>
      </div>

      {mode === 'pin' ? (
        <p className="sg-map-hint">
          روی نقشه کلیک کنید یا پین را بکشید تا موقعیت دقیق ثبت شود.
          {!webMapKey ? ' (پس از وارد کردن کلید نقشه وب نشان، لایه فارسی نشان فعال می‌شود.)' : ''}
        </p>
      ) : null}

      {mode === 'polygon' ? (
        <div className="sg-map-poly-bar">
          <span>
            روی نقشه کلیک کنید تا رئوس محدوده دلخواه رسم شود ({Array.isArray(polygonPoints) ? polygonPoints.length : 0} نقطه)
          </span>
          <div className="sg-map-poly-actions">
            <button
              type="button"
              className="ghost-button"
              disabled={!polygonPoints?.length}
              onClick={() => onPolygonChange?.((polygonPoints || []).slice(0, -1))}
            >
              بازگشت یک نقطه
            </button>
            <button
              type="button"
              className="ghost-button"
              disabled={!polygonPoints?.length}
              onClick={() => onPolygonChange?.([])}
            >
              پاک کردن محدوده
            </button>
          </div>
        </div>
      ) : null}
    </div>
  )
}
