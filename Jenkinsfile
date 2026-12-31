// Every check lives in build/ci.ps1, so a terminal run and a Jenkins run do the same work.
pipeline {
    agent none

    options {
        disableConcurrentBuilds()
        timeout(time: 90, unit: 'MINUTES')
        buildDiscarder(logRotator(numToKeepStr: '30', artifactNumToKeepStr: '5'))
    }

    stages {
        stage('Fast checks') {
            agent { label 'windows-build' }
            options { timeout(time: 20, unit: 'MINUTES') }
            steps {
                powershell './build/ci.ps1 -Suite fast; exit $LASTEXITCODE'
            }
            post {
                always {
                    junit testResults: 'artifacts/fast/*.junit.xml', allowEmptyResults: false
                    archiveArtifacts artifacts: 'artifacts/fast/**', allowEmptyArchive: true
                }
            }
        }

        stage('Android build') {
            agent { label 'windows-build' }
            options { timeout(time: 45, unit: 'MINUTES') }
            steps {
                powershell './build/ci.ps1 -Suite android; exit $LASTEXITCODE'
            }
            post {
                always {
                    archiveArtifacts artifacts: 'artifacts/android/**', allowEmptyArchive: true
                }
            }
        }
    }
}
